using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace LibGit2Sharp.Core
{
#if NET
    internal class ArrayMarshaler<[DynamicallyAccessedMembers(InteropStructureMarshaller.MarshalledMembers)] T> : IDisposable
#else
    internal class ArrayMarshaler<T> : IDisposable
#endif
    {
        private readonly IntPtr[] ptrs;

        public ArrayMarshaler(T[] objs)
        {
            ptrs = new IntPtr[objs.Length];

            for (var i = 0; i < objs.Length; i++)
            {
                IntPtr ptr = Marshal.AllocHGlobal(Marshal.SizeOf<T>());
                ptrs[i] = ptr;
                Marshal.StructureToPtr<T>(objs[i], ptr, false);
            }
        }

        public int Count
        {
            get { return ptrs.Length; }
        }

        public IntPtr[] ToArray()
        {
            return ptrs;
        }

        public void Dispose()
        {
            foreach (var ptr in ptrs)
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
    }
}
