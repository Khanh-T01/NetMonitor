using NetMonitor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();
builder.Services.AddSingleton<IAlertService, AlertService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();

app.MapRazorPages();

// API chính của Module 7
app.MapGet("/api/alerts", (IAlertService alertService, string? state) =>
{
    if (string.Equals(state, "open", StringComparison.OrdinalIgnoreCase))
        return Results.Ok(alertService.GetOpenAlerts());

    return Results.Ok(new
    {
        openCount = alertService.GetOpenAlerts().Count,
        openAlerts = alertService.GetOpenAlerts(),
        history = alertService.GetAlertHistory()
    });
});

// API giả lập để bạn tự test nhanh trên trình duyệt
if (app.Environment.IsDevelopment())
{
    app.MapGet("/api/alerts/test-ping", (IAlertService alertService, string deviceId, bool ok) =>
    {
        alertService.EvaluatePing(deviceId, ok, DateTime.UtcNow);
        alertService.ProcessPendingAlerts();
        return Results.Ok(new
        {
            source = "Simulation",
            openCount = alertService.GetOpenAlerts().Count,
            openAlerts = alertService.GetOpenAlerts()
        });
    });
}

app.Run();