using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Chomik;

// Windows Runtime ABI for the system media session manager. This keeps the
// desktop app independent of the Windows SDK NuGet projection.
internal static class MediaPlayback
{
    private const string ManagerClass =
        "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
    private static readonly Guid ManagerStatics = new("2050C4EE-11A0-57DE-AED7-C97C70338245");
    private static readonly Guid AsyncInfo = new("00000036-0000-0000-C000-000000000046");

    [DllImport("combase.dll")]
    private static extern int RoInitialize(uint initType);

    [DllImport("combase.dll")]
    private static extern void RoUninitialize();

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, uint length, out IntPtr value);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr value);

    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(IntPtr className, ref Guid iid, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ObjectGetter(IntPtr instance, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int IntGetter(IntPtr instance, out int result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ItemGetter(IntPtr instance, uint index, out IntPtr result);

    private sealed class ComPointer(IntPtr value) : IDisposable
    {
        public IntPtr Value { get; } = value;

        public T Method<T>(int slot) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(
                Marshal.ReadIntPtr(Marshal.ReadIntPtr(Value), slot * IntPtr.Size));

        public ComPointer Object(int slot)
        {
            Marshal.ThrowExceptionForHR(Method<ObjectGetter>(slot)(Value, out IntPtr result));
            return new ComPointer(result);
        }

        public int Number(int slot)
        {
            Marshal.ThrowExceptionForHR(Method<IntGetter>(slot)(Value, out int result));
            return result;
        }

        public void Dispose()
        {
            if (Value != IntPtr.Zero)
                Marshal.Release(Value);
        }
    }

    public static bool? IsPlaying()
    {
        int initialization = RoInitialize(1); // RO_INIT_MULTITHREADED
        if (initialization < 0)
            return null;
        try
        {
            return ReadSessions();
        }
        catch (COMException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            RoUninitialize();
        }
    }

    private static bool ReadSessions()
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(ManagerClass, (uint)ManagerClass.Length,
            out IntPtr className));
        try
        {
            Guid statics = ManagerStatics;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(className, ref statics, out IntPtr pointer));
            using var factory = new ComPointer(pointer);
            // IGlobalSystemMediaTransportControlsSessionManagerStatics.RequestAsync
            using var operation = factory.Object(6);
            Guid asyncInfo = AsyncInfo;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(operation.Value, in asyncInfo,
                out IntPtr infoPointer));
            using var info = new ComPointer(infoPointer);
            var timeout = Stopwatch.StartNew();
            while (info.Number(7) == 0) // IAsyncInfo.Status == Started
            {
                if (timeout.ElapsedMilliseconds > 1500)
                    throw new TimeoutException();
                Thread.Sleep(10);
            }

            using var manager = operation.Object(8); // IAsyncOperation.GetResults
            using var sessions = manager.Object(7); // SessionManager.GetSessions
            int count = sessions.Number(7); // IVectorView.Size
            for (uint index = 0; index < count; index++)
            {
                Marshal.ThrowExceptionForHR(sessions.Method<ItemGetter>(6)(sessions.Value, index,
                    out IntPtr sessionPointer));
                using var session = new ComPointer(sessionPointer);
                using var playback = session.Object(9); // Session.GetPlaybackInfo
                if (playback.Value != IntPtr.Zero && playback.Number(7) == 4) // Playing
                    return true;
            }
            return false;
        }
        finally
        {
            WindowsDeleteString(className);
        }
    }
}
