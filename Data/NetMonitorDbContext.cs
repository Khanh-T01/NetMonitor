using Microsoft.EntityFrameworkCore;
using NetMonitor.Models;

namespace NetMonitor.Data;

public class NetMonitorDbContext : DbContext
{
    public NetMonitorDbContext(DbContextOptions<NetMonitorDbContext> options)
        : base(options)
    {
    }

    public DbSet<Device> Devices => Set<Device>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Device>().ToTable("Devices", "dbo");
        modelBuilder.Entity<Device>().Property(device => device.Id).ValueGeneratedNever();
    }
}