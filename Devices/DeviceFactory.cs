using HidSharp;

namespace DeepCool_Display.Devices;

public static class DeviceFactory
{
    public const int VendorId = 13875;

    // Writes block the UI thread, so an unresponsive device has to fail faster than HidSharp's 3 s default
    public const int WriteTimeoutMilliseconds = 1000;

    // AK400 DIGITAL, AK620 DIGITAL, AK500 DIGITAL, AK500S DIGITAL
    private static readonly int[] AkSeriesProductIds = [1, 2, 3, 4];

    // AK620 G2 DIGITAL NYX, AK700 DIGITAL NYX, AK400 G2 DIGITAL NYX, AK500 G2 DIGITAL NYX
    private static readonly int[] AkG2SeriesProductIds = [41, 42, 43, 44];

    // LQ240, LQ360
    private const int LqSeriesProductId = 13;

    // AK500 DIGITAL PRO, AK620 DIGITAL PRO
    private static readonly int[] AkProSeriesProductIds = [17, 18];

    // AG300 DIGITAL, AG400 DIGITAL, AG500 DIGITAL, AG620 DIGITAL
    private const int AgSeriesProductId = 8;

    public static IDisplayDevice Create()
    {
        var devices = DeviceList.Local.GetHidDevices(VendorId).ToList();

        var g2Device = devices.FirstOrDefault(d => AkG2SeriesProductIds.Contains(d.ProductID));
        if (g2Device != null)
        {
            return new AkG2SeriesDevice(g2Device);
        }

        var lqDevice = devices.FirstOrDefault(d => d.ProductID == LqSeriesProductId);
        if (lqDevice != null)
        {
            return new LqSeriesDevice(lqDevice);
        }

        var proDevice = devices.FirstOrDefault(d => AkProSeriesProductIds.Contains(d.ProductID));
        if (proDevice != null)
        {
            return new AkProSeriesDevice(proDevice);
        }

        var akDevice = devices.FirstOrDefault(d => AkSeriesProductIds.Contains(d.ProductID));
        if (akDevice != null)
        {
            return new AkSeriesDevice(akDevice);
        }

        var agDevice = devices.FirstOrDefault(d => d.ProductID == AgSeriesProductId);
        if (agDevice != null)
        {
            return new AgSeriesDevice(agDevice);
        }

        var found = devices.Count == 0
            ? "none"
            : string.Join(", ", devices.Select(d => $"PID {d.ProductID}").Distinct());
        throw new Exception($"No supported DeepCool device found (DeepCool devices detected: {found})");
    }
}
