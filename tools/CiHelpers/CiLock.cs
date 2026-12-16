// CI-RG353V: lock helper. On FNA3D's GL thread, waiting for a lock keeps running the GL
// commands other threads queued (they may hold this lock while waiting for the GL thread).
using System.Runtime.InteropServices;
using System.Threading;

namespace CiHelpers
{
    public static class CiLock
    {
        [DllImport("libFNA3D.so.0", CallingConvention = CallingConvention.Cdecl)]
        static extern void FNA3D_PumpThreadedCommands();
        [DllImport("libFNA3D.so.0", CallingConvention = CallingConvention.Cdecl)]
        static extern int FNA3D_IsGLThread();

        public static void Enter(object o)
        {
            if (Monitor.TryEnter(o)) return;
            if (FNA3D_IsGLThread() == 0) { Monitor.Enter(o); return; }
            while (true)
            {
                FNA3D_PumpThreadedCommands();
                if (Monitor.TryEnter(o, 1)) return;
            }
        }

        public static void Enter(object o, ref bool lockTaken)
        {
            Enter(o);
            lockTaken = true;
        }

        public static void Pump() { FNA3D_PumpThreadedCommands(); }
    }
}
