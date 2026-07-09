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
        /// <summary>
        /// Members required by Marshal.SizeOf&lt;T&gt;, Marshal.StructureToPtr&lt;T&gt;,
        /// Marshal.PtrToStructure&lt;T&gt; and Marshal.DestroyStructure&lt;T&gt;.
        /// </summary>
        internal const DynamicallyAccessedMemberTypes MarshalledMembers =
            DynamicallyAccessedMemberTypes.PublicConstructors |
            DynamicallyAccessedMemberTypes.NonPublicConstructors |
            DynamicallyAccessedMemberTypes.PublicFields |
            DynamicallyAccessedMemberTypes.NonPublicFields;

        public static byte* ConvertToUnmanaged<[DynamicallyAccessedMembers(MarshalledMembers)] T>(T managed)
            where T : notnull
        {
            int size = Marshal.SizeOf<T>();
            byte* native = (byte*)Marshal.AllocHGlobal(size).ToPointer();
            Marshal.StructureToPtr<T>(managed, (IntPtr)native, fDeleteOld: false);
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
            return Marshal.PtrToStructure<T>((IntPtr)unmanaged)!;
        }

        public static void Free<[DynamicallyAccessedMembers(MarshalledMembers)] T>(byte* unmanaged)
            where T : notnull
        {
            if (unmanaged == null)
            {
                return;
            }

            var native = (IntPtr)unmanaged;
            Marshal.DestroyStructure<T>(native);
            Marshal.FreeHGlobal(native);
        }
    }
}
#endif
