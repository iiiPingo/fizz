using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Fizz
{
    /// <summary>
    /// Shares the CPU and GPU temperature Fizz just read, so other programs of the same user can show them
    /// without opening the sensors a second time. Read-only for them (they get read access only), nothing leaves the PC, no new driver.
    /// Only written while the sampler runs; readers treat a block older than a few seconds as "Fizz is not sampling".
    /// Layout (64 bytes, little endian): 0 magic "FIZR", 4 version=1, 8 sequence (odd while writing), 16 UTC ticks (long),
    /// 24 CPU temp C (float, NaN = none), 28 GPU temp C, 32 CPU load %, 36 GPU load %.
    /// </summary>
    internal sealed class SharedReadings : IDisposable
    {
        public const string MapName = @"Local\Fizz.Readings.v1";
        public const int Magic = 0x525A4946, Size = 64;

        MemoryMappedFile file;
        MemoryMappedViewAccessor view;
        int seq;
        bool failed;

        public void Publish(float cpuTemp, float gpuTemp, float cpuLoad, float gpuLoad)
        {
            if (failed) return;
            try
            {
                if (view == null) Open();
                view.Write(8, ++seq | 1);                    // odd: being written
                view.Write(16, DateTime.UtcNow.Ticks);
                view.Write(24, cpuTemp); view.Write(28, gpuTemp); view.Write(32, cpuLoad); view.Write(36, gpuLoad);
                view.Write(8, ++seq & ~1);                   // even: whole again
            }
            catch (Exception ex) { failed = true; Log.Error("SharedReadings", ex); }   // never let sharing disturb the sampler
        }

        void Open()
        {
            // an elevated Fizz would otherwise be unreadable for normal programs: allow this user to READ only (our own handle keeps write)
            var sec = new MemoryMappedFileSecurity();
            sec.AddAccessRule(new AccessRule<MemoryMappedFileRights>(WindowsIdentity.GetCurrent().User, MemoryMappedFileRights.Read, AccessControlType.Allow));
            file = MemoryMappedFile.CreateNew(MapName, Size, MemoryMappedFileAccess.ReadWrite, MemoryMappedFileOptions.None, sec, HandleInheritability.None);
            view = file.CreateViewAccessor(0, Size, MemoryMappedFileAccess.ReadWrite);
            view.Write(0, Magic); view.Write(4, 1);
        }

        public void Dispose()
        {
            try { view?.Dispose(); } catch { }
            try { file?.Dispose(); } catch { }
            view = null; file = null;
        }
    }
}
