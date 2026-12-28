using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args).AddMmsService("mms-identity");
var services = builder.Services;

services.AddSingleton(Policies.Permissions);
services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(o => o.AccessTokenMinutes > 0 && o.RefreshTokenDays > 0, "Thời hạn token phải lớn hơn 0.")
    .ValidateOnStart();
services.Configure<DemoSeedOptions>(builder.Configuration.GetSection(DemoSeedOptions.SectionName));

services.AddSingleton<JwtKeyProvider>();
services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
services.AddScoped<IJwtTokenService, JwtTokenService>();

// Identity kiểm token bằng khóa của chính nó, không gọi HTTP về mình.
services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<JwtKeyProvider>((options, keys) => options.TokenValidationParameters.IssuerSigningKey = keys.Key);

services.AddScoped<IUserRepository, UserRepository>();
services.AddScoped<IRbacRepository, RbacRepository>();
services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
services.AddScoped<IDepartmentReplicaRepository, DepartmentReplicaRepository>();

services.AddSingleton<PermissionCacheStore>();
services.AddScoped<DynamicPermissionService>();
services.AddScoped<IPermissionChecker>(sp => sp.GetRequiredService<DynamicPermissionService>());
services.AddScoped<AuthService>();
services.AddScoped<UserService>();
services.AddScoped<RoleService>();
services.AddScoped<DemoUserSeeder>();

services.AddScoped<IdentityEvents>();
services.AddScoped<ISnapshotSource, IdentitySnapshot>();
services.AddEventHandler<DepartmentChanged, DepartmentChangedHandler>();

services.AddSingleton<IMasterExcelCodec, ClosedXmlMasterExcelCodec>();
services.AddScoped<MasterImportStore>();
services.AddScoped<IdentityExcelService>();

var app = builder.Build();

await app.InitializeMmsServiceAsync();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<DemoUserSeeder>().SeedAsync();
}

app.UseMmsService();

// Chỉ phần công khai của khóa ra ngoài; các service khác dùng nó để kiểm token.
app.MapGet("/.well-known/openid-configuration", (HttpRequest request, Microsoft.Extensions.Options.IOptions<JwtOptions> jwt) =>
    Results.Json(new Dictionary<string, object>
    {
        ["issuer"]   = jwt.Value.Issuer,
        ["jwks_uri"] = $"{request.Scheme}://{request.Host}/.well-known/jwks.json",
        ["id_token_signing_alg_values_supported"] = new[] { SecurityAlgorithms.RsaSha256 }
    })).AllowAnonymous();

app.MapGet("/.well-known/jwks.json", (JwtKeyProvider keys) =>
{
    var publicKey = keys.Key.Rsa.ExportParameters(includePrivateParameters: false);
    return Results.Json(new
    {
        keys = new[]
        {
            new
            {
                kty = "RSA", use = "sig", alg = SecurityAlgorithms.RsaSha256, kid = keys.Key.KeyId,
                n = Base64UrlEncoder.Encode(publicKey.Modulus!), e = Base64UrlEncoder.Encode(publicKey.Exponent!)
            }
        }
    });
}).AllowAnonymous();

app.Run();
