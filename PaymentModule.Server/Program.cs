using System.Diagnostics;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using PaymentModule.Server.Classes;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community;

Stream logFile = File.Open(
    Path.Combine(AppContext.BaseDirectory, "debug.txt"),
    FileMode.Append,
    FileAccess.Write,
    FileShare.Read);
TextWriterTraceListener logListener = new TextWriterTraceListener(new StreamWriter(logFile, Encoding.UTF8));
Trace.Listeners.Add(logListener);
Trace.AutoFlush = true;
Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] Сервер запущен");

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<DatabaseManager>(options =>
    options.UseMySql(
        connectionString,
        ServerVersion.Parse("8.0.43-mysql"),
        mySql => mySql.EnableRetryOnFailure()));

builder.Services.AddSingleton<JwtToken>();
builder.Services.AddSingleton<ExternalDirectoryService>();
builder.Services.AddSingleton<GigaChatService>();
builder.Services.AddSingleton<ReceiptPdfService>();
builder.Services.AddSingleton<ExcelReportService>();

builder.Services.AddHttpClient("ExternalAuth", client =>
{
    var baseUrl = builder.Configuration["ExternalAuth:BaseUrl"];
    if (!string.IsNullOrWhiteSpace(baseUrl))
        client.BaseAddress = new Uri(baseUrl);
});

builder.Services.AddHttpClient("StudentsApi", client =>
{
    var baseUrl = builder.Configuration["StudentsApi:BaseUrl"];
    if (!string.IsNullOrWhiteSpace(baseUrl))
        client.BaseAddress = new Uri(baseUrl);
});

builder.Services.AddHttpClient("GigaChat", client =>
{
    client.Timeout = TimeSpan.FromSeconds(60);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
});

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles);

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = Encoding.UTF8.GetBytes(jwtSection["Key"]!);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(jwtKey)
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "PaymentModule API",
        Version = "v1"
    });

    string xmlPath = Path.Combine(AppContext.BaseDirectory, "PaymentModule.Server.xml");
    if (File.Exists(xmlPath))
        c.IncludeXmlComments(xmlPath);

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "PaymentModule API v1");
    c.RoutePrefix = "swagger";
});

app.UseAuthentication();
app.UseAuthorization();

app.Use(async (context, next) =>
{
    if (!context.Request.Path.StartsWithSegments("/api"))
    {
        await next();
        return;
    }

    var sw = Stopwatch.StartNew();
    try
    {
        await next();
    }
    catch (Exception ex)
    {
        sw.Stop();
        string errUser = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Гость";
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{errUser}] ОШИБКА {context.Request.Method} {context.Request.Path}{context.Request.QueryString} -> {ex.Message} ({sw.ElapsedMilliseconds} мс)");
        throw;
    }

    sw.Stop();
    string idUser = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Гость";
    string? fullName = context.User.FindFirstValue("full_name");
    string? role = context.User.FindFirstValue(ClaimTypes.Role);
    string userLabel = string.IsNullOrWhiteSpace(fullName) ? idUser : $"{idUser} ({fullName}, {role})";

    Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{userLabel}] {context.Request.Method} {context.Request.Path}{context.Request.QueryString} -> {context.Response.StatusCode} ({sw.ElapsedMilliseconds} мс)");
});

app.MapControllers();
app.Run();