using Microsoft.AspNetCore.Mvc;
using MimeKit;
using SendFile.Classes.Models;
using SendFile.Classes.Services;
using Serilog;
using System.Net;
using System.Net.Mail;
using SmtpClient = MailKit.Net.Smtp.SmtpClient;

var builder = WebApplication.CreateBuilder(args);

var logPath = Path.Combine(AppContext.BaseDirectory, "Logs", "app-.log");

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .WriteTo.File(
        path: logPath,
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        fileSizeLimitBytes: 10 * 1024 * 1024,
        rollOnFileSizeLimit: true,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
    .Enrich.FromLogContext()
    .CreateLogger();

builder.Host.UseSerilog();   // ← теперь без лямбды, т.к. мы уже создали Logger


var bindUrl = builder.Configuration["Gateway:BindUrl"];
if (!string.IsNullOrWhiteSpace(bindUrl))
{
    builder.WebHost.UseUrls(bindUrl);
}
// Add services to the container.

builder.Services.AddSingleton<BasicAuthValidator>();
builder.Services.AddSingleton<FirebirdDocumentRepository>();
builder.Services.AddEndpointsApiExplorer();
//builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseSerilogRequestLogging();

var allowedIps = builder.Configuration.GetSection("Security:AllowedIPs").Get<string[]>();

app.Use(async (context, next) =>
{
    var remoteIp = context.Connection.RemoteIpAddress?.ToString();

    if (!allowedIps.Contains(remoteIp))
    {
        context.Response.StatusCode = 403;
        return;
    }

    await next();
});

#pragma warning disable ASPDEPR002 // Тип или член устарел
app.MapGet("/", async (
    [FromQuery] string documentId,
    [FromQuery] string documentPinCode,
    HttpContext httpContext,
    BasicAuthValidator authValidator,
    FirebirdDocumentRepository repository,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    if (!authValidator.IsAuthorized(httpContext))
    {
        httpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"SendFile\"";
        return Results.Unauthorized();
    }

    if (string.IsNullOrWhiteSpace(documentId) || string.IsNullOrWhiteSpace(documentPinCode))
    {
        return Results.BadRequest("documentId and documentPinCode are required.");
    }

    var result = await repository.GetDocumentAsync(documentId, documentPinCode, cancellationToken);

    if (result is null)
    {
        logger.LogWarning(
            "Document not found or wrong pin. documentId={DocumentId}, remoteIp={RemoteIp}",
            documentId,
            httpContext.Connection.RemoteIpAddress?.ToString());

        return Results.NotFound("Document not found.");
    }

    logger.LogInformation(
        "Document sent. documentId={DocumentId}, fileName={FileName}, size={Size}, remoteIp={RemoteIp}",
        documentId,
        result.FileName,
        result.Content.Length,
        httpContext.Connection.RemoteIpAddress?.ToString());

    return Results.File(
        fileContents: result.Content,
        contentType: result.ContentType,
        fileDownloadName: result.FileName,
        enableRangeProcessing: false);
})
.WithName("GetDocument")
.WithOpenApi();
#pragma warning restore ASPDEPR002 // Тип или член устарел

app.MapPost("/report-error", async (
    HttpContext httpContext,
    BasicAuthValidator authValidator,
    IConfiguration configuration,
    ErrorReportRequest request,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{




    /*

        if (!authValidator.IsAuthorized(httpContext))
        {
            httpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"SendFile\"";
            return Results.Unauthorized();
        }

        logger.LogWarning(
            "Error report received. documentId={DocumentId}, phone={Phone}, comment={Comment}, remoteIp={RemoteIp}",
            request.DocumentId,
            request.Telephone,
            request.Comment,
            httpContext.Connection.RemoteIpAddress?.ToString());

        var enabled = configuration.GetValue<bool>("AdminNotification:Enabled");
        if (!enabled)
        {
            return Results.Ok(new { message = "Saved to log only." });
        }

        var smtpHost = configuration["AdminNotification:SmtpHost"];
        var smtpPort = configuration.GetValue<int>("AdminNotification:SmtpPort");
        var smtpUser = configuration["AdminNotification:SmtpUser"];
        var smtpPassword = configuration["AdminNotification:SmtpPassword"];
        var fromEmail = configuration["AdminNotification:FromEmail"];
        var toEmail = configuration["AdminNotification:ToEmail"];
        var enableSsl = configuration.GetValue<bool>("AdminNotification:EnableSsl");

        using var message = new MailMessage(fromEmail, toEmail);
        message.Subject = "Ошибка при получении документа";
        message.Body =
    $@"Телефон: {request.Telephone}
    Код документа: {request.DocumentId}
    Пин-код: {request.DocumentPinCode}
    Комментарий: {request.Comment}
    IP: {httpContext.Connection.RemoteIpAddress}";

        using var smtp = new SmtpClient(smtpHost, smtpPort)
        {
            Credentials = string.IsNullOrWhiteSpace(smtpUser)
                ? CredentialCache.DefaultNetworkCredentials
                : new NetworkCredential(smtpUser, smtpPassword),
            EnableSsl = enableSsl
        };

        await smtp.SendMailAsync(message, cancellationToken);

        return Results.Ok(new { message = "Email sent." });
    

    try { 
*/
    logger.LogWarning(
        "Error report received. documentId={DocumentId}, phone={Phone}, comment={Comment}, remoteIp={RemoteIp}",
        request.DocumentId,
        request.Telephone,
        request.Comment,
        httpContext.Connection.RemoteIpAddress?.ToString());

    var mail = new MimeMessage();
        mail.From.Add(new MailboxAddress(configuration["EmailConfiguration:MailboxAddress"], configuration["EmailConfiguration:MailboxAddress"]));
        mail.To.Add(new MailboxAddress("Recipient", configuration["EmailConfiguration:Recipient"]));
        mail.Subject = configuration["EmailConfiguration:Subject"];
        mail.Body = new TextPart("plain")
        {
            Text =
                    $@"Телефон: {request.Telephone}
                        Код документа: {request.DocumentId}
                        Пин-код: {request.DocumentPinCode}
                        Комментарий: {request.Comment}
                        IP: {httpContext.Connection.RemoteIpAddress}"
        };

        var client = new SmtpClient();
        client.ServerCertificateValidationCallback = (s, c, h, e) => true;
        client.Connect(configuration["EmailConfiguration:Server"], Int32.Parse(configuration["EmailConfiguration:Port"]), true);
        client.Authenticate(configuration["EmailConfiguration:MailboxAddress"], configuration["EmailConfiguration:Password"]);

        await client.SendAsync(mail);
        client.Disconnect(true);
  /*  }
    catch (Exception ex)
    {
        Logger.LogError("Email  sent error. Message: " + ex.Message + " Inner Message: " + ex?.InnerException?.Message);

        return false;
    }
    */
    return Results.Ok(new { message = "Email sent." });

});

//app.UseSwagger();
//app.UseSwaggerUI();

app.Run();
