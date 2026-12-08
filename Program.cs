using Microsoft.EntityFrameworkCore;
using NetMonitor.Data;
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddDbContext<NetMonitorDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("NetMonitor")));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthorization();

app.MapRazorPages();
app.MapGet("/test-db", async (NetMonitorDbContext db) =>
{
    var total = await db.Devices.CountAsync();
    return $"Đọc được {total} thiết bị từ SQL Server.";
});

app.Run();
