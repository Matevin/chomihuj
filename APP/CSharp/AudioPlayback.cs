using System;
using System.Runtime.InteropServices;

namespace Chomik;

internal static class AudioPlayback
{
    private static readonly Guid EnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid MeterInterface = new("C02216F6-8C67-4B5B-9D00-D008E73E0064");

    public static float ReadPeak()
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        object? meterObject = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(
                Type.GetTypeFromCLSID(EnumeratorClass, throwOnError: true)!)!;
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0, 1, out device));
            Guid iid = MeterInterface;
            Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23, IntPtr.Zero, out meterObject));
            var meter = (IAudioMeterInformation)meterObject;
            Marshal.ThrowExceptionForHR(meter.GetPeakValue(out float peak));
            return peak;
        }
        catch (COMException)
        {
            // No output device, or Windows is switching devices.
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
        finally
        {
            if (meterObject != null)
                Marshal.ReleaseComObject(meterObject);
            if (device != null)
                Marshal.ReleaseComObject(device);
            if (enumerator != null)
                Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int context, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig]
        int GetPeakValue(out float peak);
    }
}
