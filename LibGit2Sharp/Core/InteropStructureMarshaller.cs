#if !NETFRAMEWORK
using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace LibGit2Sharp.Core
{
    /// <summary>
    /// Allocates unmanaged memory and copies sequential-layout managed types using
    /// the same rules as the legacy <see cref="DllImportAttribute"/> marshaller.
    /// </summary>
    internal static unsafe class InteropStructureMarshaller
    {
        internal const DynamicallyAccessedMemberTypes MarshalledMembers =
            DynamicallyAccessedMemberTypes.PublicConstructors |
            DynamicallyAccessedMemberTypes.NonPublicConstructors;

        public static byte* ConvertToUnmanaged<[DynamicallyAccessedMembers(MarshalledMembers)] T>(T managed)
            where T : notnull
        {
            int size = Marshal.SizeOf<T>();
            byte* native = (byte*)Marshal.AllocHGlobal(size).ToPointer();
            Marshal.StructureToPtr(managed, (IntPtr)native, fDeleteOld: false);
            return native;
        }

        public static byte* ConvertToUnmanagedClass<[DynamicallyAccessedMembers(MarshalledMembers)] T>(T managed)
            where T : class
        {
            if (managed is null)
            {
                return null;
            }

            return ConvertToUnmanaged(managed);
        }

        public static T ConvertToManaged<[DynamicallyAccessedMembers(MarshalledMembers)] T>(byte* unmanaged)
            where T : notnull
        {
            return Marshal.PtrToStructure<T>((IntPtr)unmanaged);
        }

        public static void Free<[DynamicallyAccessedMembers(MarshalledMembers)] T>(byte* unmanaged)
            where T : notnull
        {
            if (unmanaged == null)
            {
                return;
            }

            var native = (IntPtr)unmanaged;
            Marshal.DestroyStructure(native, typeof(T));
            Marshal.FreeHGlobal(native);
        }
    }
}
#endif
