#if !NETFRAMEWORK
using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using LibGit2Sharp.Core.Handles;

namespace LibGit2Sharp.Core
{
    internal static unsafe class InMarshaller<[DynamicallyAccessedMembers(InteropStructureMarshaller.MarshalledMembers)] T>
        where T : notnull
    {
        public static byte* ConvertToUnmanaged(T managed) =>
            InteropStructureMarshaller.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InteropStructureMarshaller.Free<T>(unmanaged);
    }

    internal static unsafe class InMarshallerClass<[DynamicallyAccessedMembers(InteropStructureMarshaller.MarshalledMembers)] T>
        where T : class
    {
        public static byte* ConvertToUnmanaged(T managed) =>
            InteropStructureMarshaller.ConvertToUnmanagedClass(managed);

        public static void Free(byte* unmanaged) =>
            InteropStructureMarshaller.Free<T>(unmanaged);
    }

    internal static unsafe class RefMarshaller<[DynamicallyAccessedMembers(InteropStructureMarshaller.MarshalledMembers)] T>
        where T : notnull
    {
        public static byte* ConvertToUnmanaged(T managed) =>
            InteropStructureMarshaller.ConvertToUnmanaged(managed);

        public static T ConvertToManaged(byte* unmanaged) =>
            InteropStructureMarshaller.ConvertToManaged<T>(unmanaged);

        public static void Free(byte* unmanaged) =>
            InteropStructureMarshaller.Free<T>(unmanaged);
    }

    internal static unsafe class RefMarshallerClass<[DynamicallyAccessedMembers(InteropStructureMarshaller.MarshalledMembers)] T>
        where T : class
    {
        public static byte* ConvertToUnmanaged(T managed) =>
            InteropStructureMarshaller.ConvertToUnmanaged(managed);

        public static T ConvertToManaged(byte* unmanaged) =>
            InteropStructureMarshaller.ConvertToManaged<T>(unmanaged);

        public static void Free(byte* unmanaged) =>
            InteropStructureMarshaller.Free<T>(unmanaged);
    }

    [CustomMarshaller(typeof(GitCheckoutOpts), MarshalMode.ManagedToUnmanagedIn, typeof(GitCheckoutOptsMarshaller))]
    [CustomMarshaller(typeof(GitCheckoutOpts), MarshalMode.ManagedToUnmanagedRef, typeof(GitCheckoutOptsMarshaller))]
    internal static unsafe class GitCheckoutOptsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitCheckoutOpts managed) =>
            InMarshaller<GitCheckoutOpts>.ConvertToUnmanaged(managed);

        public static GitCheckoutOpts ConvertToManaged(byte* unmanaged) =>
            RefMarshaller<GitCheckoutOpts>.ConvertToManaged(unmanaged);

        public static void Free(byte* unmanaged) =>
            InMarshaller<GitCheckoutOpts>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitCherryPickOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitCherryPickOptionsMarshaller))]
    internal static unsafe class GitCherryPickOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitCherryPickOptions managed) =>
            InMarshallerClass<GitCherryPickOptions>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitCherryPickOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitCloneOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitCloneOptionsMarshaller))]
    [CustomMarshaller(typeof(GitCloneOptions), MarshalMode.ManagedToUnmanagedRef, typeof(GitCloneOptionsMarshaller))]
    internal static unsafe class GitCloneOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitCloneOptions managed) =>
            InMarshaller<GitCloneOptions>.ConvertToUnmanaged(managed);

        public static GitCloneOptions ConvertToManaged(byte* unmanaged) =>
            RefMarshaller<GitCloneOptions>.ConvertToManaged(unmanaged);

        public static void Free(byte* unmanaged) =>
            InMarshaller<GitCloneOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitDiffFindOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitDiffFindOptionsMarshaller))]
    internal static unsafe class GitDiffFindOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitDiffFindOptions managed) =>
            InMarshallerClass<GitDiffFindOptions>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitDiffFindOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitDescribeFormatOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitDescribeFormatOptionsMarshaller))]
    [CustomMarshaller(typeof(GitDescribeFormatOptions), MarshalMode.ManagedToUnmanagedRef, typeof(GitDescribeFormatOptionsMarshaller))]
    internal static unsafe class GitDescribeFormatOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitDescribeFormatOptions managed) =>
            InMarshaller<GitDescribeFormatOptions>.ConvertToUnmanaged(managed);

        public static GitDescribeFormatOptions ConvertToManaged(byte* unmanaged) =>
            RefMarshaller<GitDescribeFormatOptions>.ConvertToManaged(unmanaged);

        public static void Free(byte* unmanaged) =>
            InMarshaller<GitDescribeFormatOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitDescribeOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitDescribeOptionsMarshaller))]
    [CustomMarshaller(typeof(GitDescribeOptions), MarshalMode.ManagedToUnmanagedRef, typeof(GitDescribeOptionsMarshaller))]
    internal static unsafe class GitDescribeOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitDescribeOptions managed) =>
            InMarshaller<GitDescribeOptions>.ConvertToUnmanaged(managed);

        public static GitDescribeOptions ConvertToManaged(byte* unmanaged) =>
            RefMarshaller<GitDescribeOptions>.ConvertToManaged(unmanaged);

        public static void Free(byte* unmanaged) =>
            InMarshaller<GitDescribeOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitDiffOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitDiffOptionsMarshaller))]
    internal static unsafe class GitDiffOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitDiffOptions managed) =>
            InMarshallerClass<GitDiffOptions>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitDiffOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitFetchOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitFetchOptionsMarshaller))]
    internal static unsafe class GitFetchOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitFetchOptions managed) =>
            InMarshallerClass<GitFetchOptions>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitFetchOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitMergeOpts), MarshalMode.ManagedToUnmanagedIn, typeof(GitMergeOptsMarshaller))]
    [CustomMarshaller(typeof(GitMergeOpts), MarshalMode.ManagedToUnmanagedRef, typeof(GitMergeOptsMarshaller))]
    internal static unsafe class GitMergeOptsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitMergeOpts managed) =>
            InMarshaller<GitMergeOpts>.ConvertToUnmanaged(managed);

        public static GitMergeOpts ConvertToManaged(byte* unmanaged) =>
            RefMarshaller<GitMergeOpts>.ConvertToManaged(unmanaged);

        public static void Free(byte* unmanaged) =>
            InMarshaller<GitMergeOpts>.Free(unmanaged);
    }

    /// <summary>
    /// Marshaller for <see cref="GitOid"/>. Uses the blittable <see cref="git_oid"/>
    /// representation so PublishAot does not depend on runtime ByValArray marshalling.
    /// </summary>
    [CustomMarshaller(typeof(GitOid), MarshalMode.ManagedToUnmanagedIn, typeof(GitOidMarshaller))]
    [CustomMarshaller(typeof(GitOid), MarshalMode.ManagedToUnmanagedRef, typeof(GitOidMarshaller))]
    [CustomMarshaller(typeof(GitOid), MarshalMode.ManagedToUnmanagedOut, typeof(GitOidMarshaller))]
    internal static unsafe class GitOidMarshaller
    {
        public static git_oid ConvertToUnmanaged(GitOid managed)
        {
            git_oid native = default;
            if (managed.Id is null)
            {
                return native;
            }

            int length = managed.Id.Length < git_oid.Size ? managed.Id.Length : git_oid.Size;
            for (int i = 0; i < length; i++)
            {
                native.Id[i] = managed.Id[i];
            }

            return native;
        }

        public static GitOid ConvertToManaged(git_oid unmanaged)
        {
            var id = new byte[git_oid.Size];
            for (int i = 0; i < git_oid.Size; i++)
            {
                id[i] = unmanaged.Id[i];
            }

            return new GitOid { Id = id };
        }
    }

    [CustomMarshaller(typeof(GitProxyOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitProxyOptionsMarshaller))]
    [CustomMarshaller(typeof(GitProxyOptions), MarshalMode.ManagedToUnmanagedRef, typeof(GitProxyOptionsMarshaller))]
    internal static unsafe class GitProxyOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitProxyOptions managed) =>
            InMarshaller<GitProxyOptions>.ConvertToUnmanaged(managed);

        public static GitProxyOptions ConvertToManaged(byte* unmanaged) =>
            RefMarshaller<GitProxyOptions>.ConvertToManaged(unmanaged);

        public static void Free(byte* unmanaged) =>
            InMarshaller<GitProxyOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitPushOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitPushOptionsMarshaller))]
    internal static unsafe class GitPushOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitPushOptions managed) =>
            InMarshallerClass<GitPushOptions>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitPushOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitRebaseOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitRebaseOptionsMarshaller))]
    internal static unsafe class GitRebaseOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitRebaseOptions managed) =>
            InMarshallerClass<GitRebaseOptions>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitRebaseOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitRemoteCallbacks), MarshalMode.ManagedToUnmanagedIn, typeof(GitRemoteCallbacksMarshaller))]
    [CustomMarshaller(typeof(GitRemoteCallbacks), MarshalMode.ManagedToUnmanagedRef, typeof(GitRemoteCallbacksMarshaller))]
    internal static unsafe class GitRemoteCallbacksMarshaller
    {
        public static byte* ConvertToUnmanaged(GitRemoteCallbacks managed) =>
            InMarshaller<GitRemoteCallbacks>.ConvertToUnmanaged(managed);

        public static GitRemoteCallbacks ConvertToManaged(byte* unmanaged) =>
            RefMarshaller<GitRemoteCallbacks>.ConvertToManaged(unmanaged);

        public static void Free(byte* unmanaged) =>
            InMarshaller<GitRemoteCallbacks>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitRepositoryInitOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitRepositoryInitOptionsMarshaller))]
    internal static unsafe class GitRepositoryInitOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitRepositoryInitOptions managed) =>
            InMarshallerClass<GitRepositoryInitOptions>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitRepositoryInitOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitRevertOpts), MarshalMode.ManagedToUnmanagedIn, typeof(GitRevertOptsMarshaller))]
    internal static unsafe class GitRevertOptsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitRevertOpts managed) =>
            InMarshallerClass<GitRevertOpts>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitRevertOpts>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitStashApplyOpts), MarshalMode.ManagedToUnmanagedIn, typeof(GitStashApplyOptsMarshaller))]
    internal static unsafe class GitStashApplyOptsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitStashApplyOpts managed) =>
            InMarshallerClass<GitStashApplyOpts>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitStashApplyOpts>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitStatusOptions), MarshalMode.ManagedToUnmanagedIn, typeof(GitStatusOptionsMarshaller))]
    internal static unsafe class GitStatusOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(GitStatusOptions managed) =>
            InMarshallerClass<GitStatusOptions>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<GitStatusOptions>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(GitBuf), MarshalMode.ManagedToUnmanagedIn, typeof(GitBufMarshaller.ManagedToNative))]
    internal static unsafe class GitBufMarshaller
    {
        public ref struct ManagedToNative
        {
            private GitBuf managed;
            private byte* unmanaged;

            public void FromManaged(GitBuf managedValue)
            {
                managed = managedValue;
                unmanaged = InteropStructureMarshaller.ConvertToUnmanaged(managedValue);
            }

            public byte* ToUnmanaged() => unmanaged;

            public void OnInvoked()
            {
                GitBuf updated = InteropStructureMarshaller.ConvertToManaged<GitBuf>(unmanaged);
                managed.ptr = updated.ptr;
                managed.asize = updated.asize;
                managed.size = updated.size;
            }

            public void Free()
            {
                if (unmanaged == null)
                {
                    return;
                }

                Marshal.FreeHGlobal((IntPtr)unmanaged);
                unmanaged = null;
            }
        }
    }

    [CustomMarshaller(typeof(git_worktree_add_options), MarshalMode.ManagedToUnmanagedIn, typeof(GitWorktreeAddOptionsMarshaller))]
    internal static unsafe class GitWorktreeAddOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(git_worktree_add_options managed) =>
            InMarshallerClass<git_worktree_add_options>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<git_worktree_add_options>.Free(unmanaged);
    }

    [CustomMarshaller(typeof(git_worktree_prune_options), MarshalMode.ManagedToUnmanagedIn, typeof(GitWorktreePruneOptionsMarshaller))]
    internal static unsafe class GitWorktreePruneOptionsMarshaller
    {
        public static byte* ConvertToUnmanaged(git_worktree_prune_options managed) =>
            InMarshallerClass<git_worktree_prune_options>.ConvertToUnmanaged(managed);

        public static void Free(byte* unmanaged) =>
            InMarshallerClass<git_worktree_prune_options>.Free(unmanaged);
    }
}
#endif
