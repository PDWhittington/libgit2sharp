#if !NETFRAMEWORK
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace LibGit2Sharp.Core
{
    /// <summary>
    /// Marshals <see cref="git_blame_options"/> for source-generated P/Invokes.
    /// libgit2 expects a pointer to a <c>git_blame_options</c> struct; the legacy
    /// <see cref="DllImportAttribute"/> marshaller achieved the same effect for the
    /// sequential-layout reference type.
    /// </summary>
    [CustomMarshaller(typeof(git_blame_options), MarshalMode.ManagedToUnmanagedIn, typeof(GitBlameOptionsMarshaller))]
    internal static unsafe class GitBlameOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(git_blame_options managed)
        {
            if (managed is null)
            {
                return null;
            }

            int size = Marshal.SizeOf<git_blame_options>();
            byte* native = (byte*)Marshal.AllocHGlobal(size).ToPointer();
            Marshal.StructureToPtr<git_blame_options>(managed, (IntPtr)native, fDeleteOld: false);
            return native;
        }

        public static void Free(byte* unmanaged)
        {
            if (unmanaged == null)
            {
                return;
            }

            var native = (IntPtr)unmanaged;
            Marshal.DestroyStructure<git_blame_options>(native);
            Marshal.FreeHGlobal(native);
        }
    }
}
#endif
