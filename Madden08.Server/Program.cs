using Madden08.Server.Services;
using Microsoft.Extensions.FileProviders;

// Prevent thread pool starvation during startup and synchronous native DLL operations
// The tdbaccess.dll uses synchronous P/Invoke, so we need adequate thread pool capacity
ThreadPool.SetMinThreads(workerThreads: 8, completionPortThreads: 8);

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton(Madden08.Server.Services.GameSettings.ForCurrentUser());
{
    var root = builder.Environment.ContentRootPath;
    Madden08.Server.Services.GameWriteGuard.Default = new(() => Madden08.Server.Services.GameSettings.ForCurrentUser().Load(),
        () => [Path.Combine(root, "playground"), Path.Combine(root, "uploads"), Path.GetTempPath()]);
}
builder.Services.AddSingleton<MaddenService>();
builder.Services.AddSingleton<PlaybookFileService>();
builder.Services.AddSingleton<PlaybookService>();
builder.Services.AddSingleton<PortraitService>();
builder.Services.AddSingleton<WorkspaceService>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", p => p.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
});

// Configure upload limits
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.MaxRequestBodySize = 64 * 1024 * 1024; // 64 MB
});
builder.Services.Configure<Microsoft.AspNetCore.Builder.IISServerOptions>(options =>
{
    options.MaxRequestBodySize = 64 * 1024 * 1024; // 64 MB
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowAll");

// Serve static files from Resources folder at /resources/
var resourcesPath = Path.Combine(builder.Environment.ContentRootPath, "Resources");
if (Directory.Exists(resourcesPath))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(resourcesPath),
        RequestPath = "/resources"
    });
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
