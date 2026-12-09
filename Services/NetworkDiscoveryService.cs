using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using NetMonitor.Pages;

namespace NetMonitor.Services;

public sealed class NetworkDiscoveryService : BackgroundService
{
    static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(30);
    const int PingTimeoutMilliseconds = 700;
    const int MaxHostsPerInterface = 1024;
    readonly ILogger<NetworkDiscoveryService> logger;

    public NetworkDiscoveryService(ILogger<NetworkDiscoveryService> logger)
    {
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ScanNetworksAsync(stoppingToken);

        using var timer = new PeriodicTimer(ScanInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await ScanNetworksAsync(stoppingToken);
        }
    }

    async Task ScanNetworksAsync(CancellationToken cancellationToken)
    {
        try
        {
            await PingKnownDevicesAsync(cancellationToken);
            var networks = GetLocalNetworks();
            await Task.WhenAll(networks.Select(network => ScanNetworkAsync(network, cancellationToken)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Automatic network discovery failed.");
        }
    }

    async Task PingKnownDevicesAsync(CancellationToken cancellationToken)
    {
        var devices = DevicesModel.GetSnapshot();
        using var limiter = new SemaphoreSlim(32);

        await Task.WhenAll(devices.Select(async device =>
        {
            await limiter.WaitAsync(cancellationToken);
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(device.IP, PingTimeoutMilliseconds);
                DevicesModel.SetPingResult(
                    device.IP,
                    reply.Status == IPStatus.Success,
                    reply.Status == IPStatus.Success ? reply.RoundtripTime : null);
            }
            catch (PingException)
            {
                DevicesModel.SetPingResult(device.IP, false, null);
            }
            finally
            {
                limiter.Release();
            }
        }));
    }

    async Task ScanNetworkAsync((uint Network, uint Broadcast, int HostCount) network, CancellationToken cancellationToken)
    {
        var addresses = Enumerable.Range(1, network.HostCount - 2)
            .Select(host => new IPAddress(network.Network + (uint)host))
            .ToArray();
        using var limiter = new SemaphoreSlim(32);

        await Task.WhenAll(addresses.Select(async address =>
        {
            await limiter.WaitAsync(cancellationToken);
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(address, PingTimeoutMilliseconds);
                if (reply.Status != IPStatus.Success) return;

                var ip = address.ToString();
                DevicesModel.RegisterDiscovered(ip);
                DevicesModel.SetPingResult(ip, true, reply.RoundtripTime);
                logger.LogDebug("Discovered device at {IpAddress} ({RoundTripTime} ms).", ip, reply.RoundtripTime);
            }
            catch (PingException)
            {
            }
            finally
            {
                limiter.Release();
            }
        }));
    }

    static IEnumerable<(uint Network, uint Broadcast, int HostCount)> GetLocalNetworks()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up ||
                adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            foreach (var address in adapter.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily != AddressFamily.InterNetwork || address.IPv4Mask == null)
                    continue;

                var ip = ToUInt32(address.Address);
                var mask = ToUInt32(address.IPv4Mask);
                var hostCount = (long)(~mask) + 1;
                if (hostCount < 4 || hostCount > MaxHostsPerInterface)
                    continue;

                yield return (ip & mask, (ip & mask) | ~mask, (int)hostCount);
            }
        }
    }

    static uint ToUInt32(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
        return BitConverter.ToUInt32(bytes, 0);
    }
}
