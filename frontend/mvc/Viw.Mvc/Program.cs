using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Viw.Mvc.Filters;
using Viw.Mvc.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddResponseCompression(options => {
    options.EnableForHttps = true;
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
});
builder.AddVoterAuthentication();
builder.Services.AddScoped<PlayerRatingsClient>();
builder.Services.AddScoped<PortalResponseFilter>();
builder.Services.AddRateLimiter(options => {
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("wiki-report", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddControllersWithViews(options => {
    options.Filters.AddService<PortalResponseFilter>();
    if (builder.Configuration["Media:Driver"] == "R2") options.Filters.Add<MediaLinkFilter>();
    if (!string.IsNullOrWhiteSpace(builder.Configuration["Visits:Key"])) options.Filters.Add<VisitFilter>();
});
builder.Services.AddHttpClient("visits", (services, client) => {
    client.BaseAddress = new Uri(services.GetRequiredService<IOptions<ViwApiOptions>>().Value.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(2);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHealthChecks();
builder.Services.AddOptions<ViwApiOptions>()
    .Bind(builder.Configuration.GetSection(ViwApiOptions.SectionName))
    .Validate(options => ViwApiOptions.IsValidBaseUrl(options.BaseUrl), "ViwApi:BaseUrl deve ser uma URL HTTP ou HTTPS absoluta, sem credenciais, query ou fragmento, terminada em /.")
    .ValidateOnStart();
builder.Services.AddOptions<SiteOptions>().Bind(builder.Configuration.GetSection("Site"))
    .Validate(options => SiteOptions.IsValidUrl(options.PublicBaseUrl), "Site:PublicBaseUrl deve ser a origem pública absoluta, sem caminho, credenciais, query ou fragmento.")
    .Validate(options => builder.Environment.IsDevelopment() || options.PublicBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase), "Use HTTPS na URL pública em produção.")
    .ValidateOnStart();
builder.Services.AddHttpClient<ViwApiClient>((services, client) =>
{
    client.BaseAddress = new Uri(services.GetRequiredService<IOptions<ViwApiOptions>>().Value.BaseUrl);
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddHttpClient("media", client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
var redis = builder.Configuration.GetConnectionString("Redis");
var restUrl = builder.Configuration["UPSTASH_REDIS_REST_URL"];
var restToken = builder.Configuration["UPSTASH_REDIS_REST_TOKEN"];
var hasRest = !string.IsNullOrWhiteSpace(restUrl) || !string.IsNullOrWhiteSpace(restToken);
if (hasRest)
{
    if (!Uri.TryCreate(restUrl, UriKind.Absolute, out var endpoint) || endpoint.Scheme != "https" ||
        !endpoint.Host.EndsWith(".upstash.io", StringComparison.OrdinalIgnoreCase) || !endpoint.IsDefaultPort ||
        endpoint.UserInfo.Length != 0 || endpoint.PathAndQuery != "/" || endpoint.Fragment.Length != 0 ||
        string.IsNullOrWhiteSpace(restToken) || restToken.Any(char.IsWhiteSpace))
        throw new InvalidOperationException("Configure a origem HTTPS e o token REST do Upstash.");

    builder.Services.AddHttpClient("upstash", client =>
    {
        client.BaseAddress = endpoint;
        client.DefaultRequestHeaders.Authorization = new("Bearer", restToken);
        client.Timeout = TimeSpan.FromSeconds(2);
    }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    builder.Services.AddSingleton<UpstashStore>();
}
if (!string.IsNullOrWhiteSpace(redis))
{
    var configuration = ConfigurationOptions.Parse(redis);
    if (!builder.Environment.IsDevelopment() && !configuration.Ssl)
        throw new InvalidOperationException("Redis TCP exige TLS em produção.");
    if (hasRest && (configuration.EndPoints.Count != 1 ||
        configuration.EndPoints[0] is not System.Net.DnsEndPoint host ||
        !host.Host.Equals(new Uri(restUrl!).Host, StringComparison.OrdinalIgnoreCase) ||
        configuration.DefaultDatabase is > 0))
        throw new InvalidOperationException("TCP e HTTPS devem apontar para o mesmo banco Upstash.");
    builder.Services.AddSingleton(configuration);
    builder.Services.AddSingleton<IPortalStore, RedisStore>();
    configuration.AbortOnConnectFail = false;
    configuration.BacklogPolicy = BacklogPolicy.FailFast;
    configuration.ConnectRetry = 1;
    configuration.ConnectTimeout = 2000;
    configuration.AsyncTimeout = 1500;
}
else if (hasRest)
    builder.Services.AddSingleton<IPortalStore>(services => services.GetRequiredService<UpstashStore>());
if (hasRest || !string.IsNullOrWhiteSpace(redis))
    builder.Services.AddSingleton<PortalCache>();
builder.Services.Configure<InstagramOptions>(builder.Configuration.GetSection("Instagram"));
builder.Services.AddHttpClient<InstagramFeedService>(client =>
{
    client.BaseAddress = new Uri("https://graph.instagram.com/v27.0/");
    client.Timeout = TimeSpan.FromSeconds(5);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<SeoService>();
builder.Services.AddScoped<SitemapService>();
builder.Services.Configure<ForwardedHeadersOptions>(options => options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);
builder.Services.AddHttpsRedirection(options =>
{
    options.RedirectStatusCode = StatusCodes.Status301MovedPermanently;
    options.HttpsPort = 443;
});
var app = builder.Build();
app.UseForwardedHeaders();
app.UseWhen(ctx => HttpMethods.IsGet(ctx.Request.Method) && !ctx.Request.Path.StartsWithSegments("/wiki/jogadores"),
    branch => branch.UseResponseCompression());
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/erro");
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseRequestLocalization(new RequestLocalizationOptions {
    DefaultRequestCulture = new RequestCulture("pt-BR"),
    SupportedCultures = [CultureInfo.GetCultureInfo("pt-BR")], SupportedUICultures = [CultureInfo.GetCultureInfo("pt-BR")]
});
app.UseStatusCodePagesWithReExecute("/erro/{0}");
app.UseRouting();
app.Use(PortalCache.TrackAsync);
app.UseRateLimiter();
app.UseAuthentication();
app.MapHealthChecks("/health/live");
app.MapStaticAssets();
app.MapControllers().WithStaticAssets();
app.Run();

public partial class Program { }
