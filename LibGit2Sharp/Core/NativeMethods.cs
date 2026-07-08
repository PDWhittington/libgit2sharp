using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.ConstrainedExecution;
using System.Runtime.InteropServices;
using LibGit2Sharp.Core.Handles;
#if NET
using System.Reflection;
using System.Runtime.InteropServices.Marshalling;
#endif

// Restrict the set of directories where the native library is loaded from to safe directories.
[assembly: DefaultDllImportSearchPaths(
    DllImportSearchPath.AssemblyDirectory
        | DllImportSearchPath.ApplicationDirectory
        | DllImportSearchPath.SafeDirectories
)]

namespace LibGit2Sharp.Core
{
    internal static partial class NativeMethods
    {
        public const uint GIT_PATH_MAX = 4096;
        private const string libgit2 = NativeDllName.Name;

        // An object tied to the lifecycle of the NativeMethods static class.
        // This will handle initialization and shutdown of the underlying
        // native library.
        private static NativeShutdownObject shutdownObject;

        static NativeMethods()
        {
            if (Platform.IsRunningOnNetFramework() || Platform.IsRunningOnNetCore())
            {
                // Use NativeLibrary when available.
                if (!TryUseNativeLibrary())
                {
                    // NativeLibrary is not available, fall back.

                    // Use GlobalSettings.NativeLibraryPath when set.
                    // Try to load the .dll from the path explicitly.
                    // If this call succeeds further DllImports will find the library loaded and not attempt to load it again.
                    // If it fails the next DllImport will load the library from safe directories.
                    string nativeLibraryPath = GetGlobalSettingsNativeLibraryPath();

                    if (nativeLibraryPath != null)
                    {
                        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                        {
                            LoadWindowsLibrary(nativeLibraryPath);
                        }
                        else
                        {
                            LoadUnixLibrary(nativeLibraryPath, RTLD_NOW);
                        }
                    }
                }
            }

            InitializeNativeLibrary();
        }

        private static string GetGlobalSettingsNativeLibraryPath()
        {
            string nativeLibraryDir = GlobalSettings.GetAndLockNativeLibraryPath();

            if (nativeLibraryDir == null)
            {
                return null;
            }

            return Path.Combine(nativeLibraryDir, libgit2 + Platform.GetNativeLibraryExtension());
        }

#if NETFRAMEWORK
        private static bool TryUseNativeLibrary() => false;
#else
        private static bool TryUseNativeLibrary()
        {
            NativeLibrary.SetDllImportResolver(typeof(NativeMethods).Assembly, ResolveDll);

            return true;
        }

        private static IntPtr ResolveDll(
            string libraryName,
            Assembly assembly,
            DllImportSearchPath? searchPath
        )
        {
            IntPtr handle = IntPtr.Zero;

            if (libraryName == libgit2)
            {
                // Use GlobalSettings.NativeLibraryPath when set.
                string nativeLibraryPath = GetGlobalSettingsNativeLibraryPath();

                if (
                    nativeLibraryPath != null
                    && NativeLibrary.TryLoad(nativeLibraryPath, out handle)
                )
                {
                    return handle;
                }

                // Use Default DllImport resolution.
                if (NativeLibrary.TryLoad(libraryName, assembly, searchPath, out handle))
                {
                    return handle;
                }

                // We carry a number of .so files for Linux which are linked against various
                // libc/OpenSSL libraries. Try them out.
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    // The libraries are located at 'runtimes/<rid>/native/lib{libraryName}.so'
                    // The <rid> ends with the processor architecture. e.g. fedora-x64.
                    string assemblyDirectory = Path.GetDirectoryName(AppContext.BaseDirectory);
                    string processorArchitecture = RuntimeInformation
                        .ProcessArchitecture.ToString()
                        .ToLowerInvariant();
                    string runtimesDirectory = Path.Combine(assemblyDirectory, "runtimes");

                    if (Directory.Exists(runtimesDirectory))
                    {
                        foreach (
                            var runtimeFolder in Directory.GetDirectories(
                                runtimesDirectory,
                                $"*-{processorArchitecture}"
                            )
                        )
                        {
                            string libPath = Path.Combine(
                                runtimeFolder,
                                "native",
                                $"lib{libraryName}.so"
                            );

                            if (NativeLibrary.TryLoad(libPath, out handle))
                            {
                                return handle;
                            }
                        }
                    }
                }
            }

            return handle;
        }
#endif

        public const int RTLD_NOW = 0x002;

        [DllImport("libdl", EntryPoint = "dlopen")]
        private static extern IntPtr LoadUnixLibrary(string path, int flags);

        [DllImport("kernel32", EntryPoint = "LoadLibrary")]
        private static extern IntPtr LoadWindowsLibrary(string path);

        // Avoid inlining this method because otherwise mono's JITter may try
        // to load the library _before_ we've configured the path.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void InitializeNativeLibrary()
        {
            int initCounter;
            try { }
            finally // avoid thread aborts
            {
                // Initialization can be called multiple times as long as there is a corresponding shutdown to each initialization.
                initCounter = git_libgit2_init();
                shutdownObject = new NativeShutdownObject();
            }

            // Configure the OpenSSL locking on the first initialization of the library in the current process.
            if (initCounter == 1)
            {
                git_openssl_set_locking();
            }
        }

        // Shutdown the native library in a finalizer.
        private sealed class NativeShutdownObject : CriticalFinalizerObject
        {
            ~NativeShutdownObject()
            {
                git_libgit2_shutdown();
            }
        }

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe GitError* git_error_last();
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial GitError* git_error_last();
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_error_set_str(
            GitErrorCategory error_class,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler))]
                string errorString);

#else
        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_error_set_str(
            GitErrorCategory error_class,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string errorString);
#endif




#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void git_error_set_oom();

#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial void git_error_set_oom();

#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe uint git_blame_get_hunk_count(git_blame* blame);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial uint git_blame_get_hunk_count(git_blame* blame);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_blame_hunk* git_blame_get_hunk_byindex(
            git_blame* blame,
            uint index
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_blame_hunk* git_blame_get_hunk_byindex(
            git_blame* blame,
            uint index
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_blame_file(
            out git_blame* blame,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path,
            git_blame_options options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_blame_file(
            out git_blame* blame,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path,
            [MarshalUsing(typeof(GitBlameOptionsMarshaller))] git_blame_options options
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_blame_free(git_blame* blame);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_blame_free(git_blame* blame);
#endif

        //TODO
#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_blob_create_from_disk(
            ref GitOid id,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_blob_create_from_disk(
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id,
            git_repository* repo,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath path
        );
#endif


        //TODO
#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_blob_create_from_workdir(
            ref GitOid id,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath relative_path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_blob_create_from_workdir(
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id,
            git_repository* repo,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath relative_path
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_blob_create_from_stream(
            out IntPtr stream,
            git_repository* repositoryPtr,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string hintpath
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_blob_create_from_stream(
            out IntPtr stream,
            git_repository* repositoryPtr,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string hintpath
        );
#endif


#if NETFRAMEWORK //-- Added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_blob_create_from_stream_commit(
            ref GitOid oid,
            IntPtr stream
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_blob_create_from_stream_commit(
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid oid,
            IntPtr stream
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_blob_filtered_content(
            GitBuf buf,
            git_object* blob,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string as_path,
            [MarshalAs(UnmanagedType.Bool)] bool check_for_binary_data
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_blob_filtered_content(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            git_object* blob,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string as_path,
            [MarshalAs(UnmanagedType.Bool)] bool check_for_binary_data
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe IntPtr git_blob_rawcontent(git_object* blob);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial IntPtr git_blob_rawcontent(git_object* blob);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe long git_blob_rawsize(git_object* blob);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial long git_blob_rawsize(git_object* blob);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_branch_create_from_annotated(
            out git_reference* ref_out,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string branch_name,
            git_annotated_commit* target,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_branch_create_from_annotated(
            out git_reference* ref_out,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string branch_name,
            git_annotated_commit* target,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_branch_delete(git_reference* reference);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_branch_delete(git_reference* reference);
#endif

        //TODO -- research
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int branch_foreach_callback(
            IntPtr branch_name,
            GitBranchType branch_type,
            IntPtr payload
        );

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void git_branch_iterator_free(IntPtr iterator);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial void git_branch_iterator_free(IntPtr iterator);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_branch_iterator_new(
            out IntPtr iter_out,
            IntPtr repo,
            GitBranchType branch_type
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_branch_iterator_new(
            out IntPtr iter_out,
            IntPtr repo,
            GitBranchType branch_type
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_branch_move(
            out git_reference* ref_out,
            git_reference* reference,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string new_branch_name,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_branch_move(
            out git_reference* ref_out,
            git_reference* reference,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string new_branch_name,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_branch_next(
            out IntPtr ref_out,
            out GitBranchType type_out,
            IntPtr iter
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_branch_next(
            out IntPtr ref_out,
            out GitBranchType type_out,
            IntPtr iter
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_branch_remote_name(
            GitBuf buf,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string canonical_branch_name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_branch_remote_name(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string canonical_branch_name
        );
#endif


        //TODO -- research
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int commit_signing_callback(
            IntPtr signature,
            IntPtr signature_field,
            IntPtr commit_content,
            IntPtr payload
        );

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_rebase_init(
            out git_rebase* rebase,
            git_repository* repo,
            git_annotated_commit* branch,
            git_annotated_commit* upstream,
            git_annotated_commit* onto,
            GitRebaseOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_rebase_init(
            out git_rebase* rebase,
            git_repository* repo,
            git_annotated_commit* branch,
            git_annotated_commit* upstream,
            git_annotated_commit* onto,
            [MarshalUsing(typeof(GitRebaseOptionsMarshaller))] GitRebaseOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_rebase_open(
            out git_rebase* rebase,
            git_repository* repo,
            GitRebaseOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_rebase_open(
            out git_rebase* rebase,
            git_repository* repo,
            [MarshalUsing(typeof(GitRebaseOptionsMarshaller))] GitRebaseOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_rebase_operation_entrycount(git_rebase* rebase);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_rebase_operation_entrycount(git_rebase* rebase);
#endif

#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_rebase_operation_current(git_rebase* rebase);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_rebase_operation_current(git_rebase* rebase);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_rebase_operation* git_rebase_operation_byindex(
            git_rebase* rebase,
            UIntPtr index
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_rebase_operation* git_rebase_operation_byindex(
            git_rebase* rebase,
            UIntPtr index
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_rebase_next(
            out git_rebase_operation* operation,
            git_rebase* rebase
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_rebase_next(
            out git_rebase_operation* operation,
            git_rebase* rebase
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_rebase_commit(
            ref GitOid id,
            git_rebase* rebase,
            git_signature* author,
            git_signature* committer,
            IntPtr message_encoding,
            IntPtr message
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_rebase_commit(
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id,
            git_rebase* rebase,
            git_signature* author,
            git_signature* committer,
            IntPtr message_encoding,
            IntPtr message
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_rebase_abort(git_rebase* rebase);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_rebase_abort(git_rebase* rebase);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_rebase_finish(
            git_rebase* repo,
            git_signature* signature
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_rebase_finish(
            git_rebase* repo,
            git_signature* signature
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_rebase_free(git_rebase* rebase);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_rebase_free(git_rebase* rebase);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_rename(
            ref GitStrArray problems,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string old_name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string new_name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_rename(
            ref GitStrArray problems,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string old_name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string new_name
        );
#endif


        //Todo
#if NETFRAMEWORK
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_remote_rename_problem_cb(
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
            )]
                string problematic_refspec,
            IntPtr payload
        );
#else
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_remote_rename_problem_cb(
            [MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] string problematic_refspec,
            IntPtr payload
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_branch_upstream_name(
            GitBuf buf,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string referenceName
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_branch_upstream_name(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string referenceName
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void git_buf_dispose(GitBuf buf);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial void git_buf_dispose([MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_checkout_tree(
            git_repository* repo,
            git_object* treeish,
            ref GitCheckoutOpts opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_checkout_tree(
            git_repository* repo,
            git_object* treeish,
            [MarshalUsing(typeof(GitCheckoutOptsMarshaller))] ref GitCheckoutOpts opts
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_checkout_index(
            git_repository* repo,
            git_object* treeish,
            ref GitCheckoutOpts opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_checkout_index(
            git_repository* repo,
            git_object* treeish,
            [MarshalUsing(typeof(GitCheckoutOptsMarshaller))] ref GitCheckoutOpts opts
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_clone(
            out git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string origin_url,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath workdir_path,
            ref GitCloneOptions opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_clone(
            out git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string origin_url,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath workdir_path,
            [MarshalUsing(typeof(GitCloneOptionsMarshaller))] ref GitCloneOptions opts
        );
#endif


#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_signature* git_commit_author(git_object* commit);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_signature* git_commit_author(git_object* commit);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_signature* git_commit_committer(git_object* commit);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_signature* git_commit_committer(git_object* commit);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_commit_create_from_ids(
            out GitOid id,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string updateRef,
            git_signature* author,
            git_signature* committer,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string encoding,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string message,
            ref GitOid tree,
            UIntPtr parentCount,
            [MarshalAs(UnmanagedType.LPArray)] [In] IntPtr[] parents
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_commit_create_from_ids(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid id,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string updateRef,
            git_signature* author,
            git_signature* committer,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string encoding,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string message,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid tree,
            UIntPtr parentCount,
            [MarshalAs(UnmanagedType.LPArray)] [In] IntPtr[] parents
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_commit_create_buffer(
            GitBuf res,
            git_repository* repo,
            git_signature* author,
            git_signature* committer,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string encoding,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string message,
            git_object* tree,
            UIntPtr parent_count,
            IntPtr* parents /* git_commit** originally */
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_commit_create_buffer(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf res,
            git_repository* repo,
            git_signature* author,
            git_signature* committer,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string encoding,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string message,
            git_object* tree,
            UIntPtr parent_count,
            IntPtr* parents /* git_commit** originally */
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_commit_create_with_signature(
            out GitOid id,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string commit_content,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string signature,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string signature_field
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_commit_create_with_signature(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid id,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string commit_content,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string signature,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string signature_field
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_commit_message(git_object* commit);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_commit_message(git_object* commit);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_commit_summary(git_object* commit);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_commit_summary(git_object* commit);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_commit_message_encoding(git_object* commit);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_commit_message_encoding(git_object* commit);
#endif


#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_commit_parent_id(git_object* commit, uint n);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_commit_parent_id(git_object* commit, uint n);
#endif

#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe uint git_commit_parentcount(git_object* commit);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial uint git_commit_parentcount(git_object* commit);
#endif

#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_commit_tree_id(git_object* commit);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_commit_tree_id(git_object* commit);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_commit_extract_signature(
            GitBuf signature,
            GitBuf signed_data,
            git_repository* repo,
            ref GitOid commit_id,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string field
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_commit_extract_signature(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf signature,
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf signed_data,
            git_repository* repo,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid commit_id,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string field
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_delete_entry(
            git_config* cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_delete_entry(
            git_config* cfg,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_lock(out IntPtr txn, git_config* config);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_lock(out IntPtr txn, git_config* config);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_delete_multivar(
            git_config* cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string regexp
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_delete_multivar(
            git_config* cfg,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string regexp
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_set_multivar(
            git_config* cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string regexp,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string value
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_set_multivar(
            git_config* cfg,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string regexp,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string value
        );
#endif


#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_config_find_global(GitBuf global_config_path);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_config_find_global([MarshalUsing(typeof(GitBufMarshaller))] GitBuf global_config_path);
#endif

#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_config_find_system(GitBuf system_config_path);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_config_find_system([MarshalUsing(typeof(GitBufMarshaller))] GitBuf system_config_path);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_config_find_xdg(GitBuf xdg_config_path);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_config_find_xdg([MarshalUsing(typeof(GitBufMarshaller))] GitBuf xdg_config_path);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_config_find_programdata(GitBuf programdata_config_path);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_config_find_programdata([MarshalUsing(typeof(GitBufMarshaller))] GitBuf programdata_config_path);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_config_free(git_config* cfg);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_config_free(git_config* cfg);
#endif

#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_config_entry_free(GitConfigEntry* entry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_config_entry_free(GitConfigEntry* entry);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_get_entry(
            out GitConfigEntry* entry,
            git_config* cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_get_entry(
            out GitConfigEntry* entry,
            git_config* cfg,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_add_file_ondisk(
            git_config* cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath path,
            uint level,
            git_repository* repo,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_add_file_ondisk(
            git_config* cfg,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath path,
            uint level,
            git_repository* repo,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_new(out git_config* cfg);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_new(out git_config* cfg);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_open_level(
            out git_config* cfg,
            git_config* parent,
            uint level
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_open_level(
            out git_config* cfg,
            git_config* parent,
            uint level
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_config_parse_bool(
            [MarshalAs(UnmanagedType.Bool)] out bool value,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string valueToParse
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_config_parse_bool(
            [MarshalAs(UnmanagedType.Bool)] out bool value,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string valueToParse
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_config_parse_int32(
            [MarshalAs(UnmanagedType.I4)] out int value,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string valueToParse
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_config_parse_int32(
            [MarshalAs(UnmanagedType.I4)] out int value,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string valueToParse
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_config_parse_int64(
            [MarshalAs(UnmanagedType.I8)] out long value,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string valueToParse
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_config_parse_int64(
            [MarshalAs(UnmanagedType.I8)] out long value,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string valueToParse
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_set_bool(
            git_config* cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(UnmanagedType.Bool)] bool value
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_set_bool(
            git_config* cfg,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalAs(UnmanagedType.Bool)] bool value
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_set_int32(
            git_config* cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            int value
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_set_int32(
            git_config* cfg,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            int value
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_set_int64(
            git_config* cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            long value
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_set_int64(
            git_config* cfg,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            long value
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_set_string(
            git_config* cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string value
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_set_string(
            git_config* cfg,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string value
        );
#endif


        //Todo -- research
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int config_foreach_callback(IntPtr entry, IntPtr payload);

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_foreach(
            git_config* cfg,
            config_foreach_callback callback,
            IntPtr payload
        );

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_config_iterator_glob_new(
            out IntPtr iter,
            IntPtr cfg,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string regexp
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_config_iterator_glob_new(
            out IntPtr iter,
            IntPtr cfg,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string regexp
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_config_next(out IntPtr entry, IntPtr iter);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_config_next(out IntPtr entry, IntPtr iter);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void git_config_iterator_free(IntPtr iter);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial void git_config_iterator_free(IntPtr iter);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_config_snapshot(
            out git_config* @out,
            git_config* config
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_config_snapshot(
            out git_config* @out,
            git_config* config
        );
#endif

        // Ordinarily we would decorate the `url` parameter with the StrictUtf8Marshaler like we do everywhere
        // else, but apparently doing a native->managed callback with the 64-bit version of CLR 2.0 can
        // sometimes vomit when using a custom IMarshaler.  So yeah, don't do that.  If you need the url,
        // call StrictUtf8Marshaler.FromNative manually.  See the discussion here:
        // http://social.msdn.microsoft.com/Forums/en-US/netfx64bit/thread/1eb746c6-d695-4632-8a9e-16c4fa98d481
        // Todo -- research
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_cred_acquire_cb(
            out IntPtr cred,
            IntPtr url,
            IntPtr username_from_url,
            GitCredentialType allowed_types,
            IntPtr payload
        );

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_cred_default_new(out IntPtr cred);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_cred_default_new(out IntPtr cred);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_cred_userpass_plaintext_new(
            out IntPtr cred,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string username,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string password
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_cred_userpass_plaintext_new(
            out IntPtr cred,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string username,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string password
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void git_cred_free(IntPtr cred);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial void git_cred_free(IntPtr cred);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_describe_commit(
            out git_describe_result* describe,
            git_object* committish,
            ref GitDescribeOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_describe_commit(
            out git_describe_result* describe,
            git_object* committish,
            [MarshalUsing(typeof(GitDescribeOptionsMarshaller))] ref GitDescribeOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_describe_format(
            GitBuf buf,
            git_describe_result* describe,
            ref GitDescribeFormatOptions options
        );

#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_describe_format(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            git_describe_result* describe,
            [MarshalUsing(typeof(GitDescribeFormatOptionsMarshaller))] ref GitDescribeFormatOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_describe_result_free(git_describe_result* describe);

#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_describe_result_free(git_describe_result* describe);
#endif

#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_diff_free(git_diff* diff);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_diff_free(git_diff* diff);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_diff_tree_to_tree(
            out git_diff* diff,
            git_repository* repo,
            git_object* oldTree,
            git_object* newTree,
            GitDiffOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_diff_tree_to_tree(
            out git_diff* diff,
            git_repository* repo,
            git_object* oldTree,
            git_object* newTree,
            [MarshalUsing(typeof(GitDiffOptionsMarshaller))] GitDiffOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_diff_tree_to_index(
            out git_diff* diff,
            git_repository* repo,
            git_object* oldTree,
            git_index* index,
            GitDiffOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_diff_tree_to_index(
            out git_diff* diff,
            git_repository* repo,
            git_object* oldTree,
            git_index* index,
            [MarshalUsing(typeof(GitDiffOptionsMarshaller))] GitDiffOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_diff_merge(git_diff* onto, git_diff* from);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_diff_merge(git_diff* onto, git_diff* from);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_diff_index_to_workdir(
            out git_diff* diff,
            git_repository* repo,
            git_index* index,
            GitDiffOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_diff_index_to_workdir(
            out git_diff* diff,
            git_repository* repo,
            git_index* index,
            [MarshalUsing(typeof(GitDiffOptionsMarshaller))] GitDiffOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_diff_tree_to_workdir(
            out git_diff* diff,
            git_repository* repo,
            git_object* oldTree,
            GitDiffOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_diff_tree_to_workdir(
            out git_diff* diff,
            git_repository* repo,
            git_object* oldTree,
            [MarshalUsing(typeof(GitDiffOptionsMarshaller))] GitDiffOptions options
        );
#endif

        //Todo -- researcb
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal unsafe delegate int git_diff_file_cb(
            [In] git_diff_delta* delta,
            float progress,
            IntPtr payload
        );

        //Todo -- researcb
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal unsafe delegate int git_diff_hunk_cb(
            [In] git_diff_delta* delta,
            [In] GitDiffHunk hunk,
            IntPtr payload
        );

        //Todo -- researcb
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal unsafe delegate int git_diff_line_cb(
            [In] git_diff_delta* delta,
            [In] GitDiffHunk hunk,
            [In] GitDiffLine line,
            IntPtr payload
        );

        //Todo -- researcb
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal unsafe delegate int git_diff_binary_cb(
            [In] git_diff_delta* delta,
            [In] GitDiffBinary binary,
            IntPtr payload
        );

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_diff_blobs(
            git_object* oldBlob,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string old_as_path,
            git_object* newBlob,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string new_as_path,
            GitDiffOptions options,
            git_diff_file_cb fileCallback,
            git_diff_binary_cb binaryCallback,
            git_diff_hunk_cb hunkCallback,
            git_diff_line_cb lineCallback,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_diff_blobs(
            git_object* oldBlob,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string old_as_path,
            git_object* newBlob,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string new_as_path,
            [MarshalUsing(typeof(GitDiffOptionsMarshaller))] GitDiffOptions options,
            git_diff_file_cb fileCallback,
            git_diff_binary_cb binaryCallback,
            git_diff_hunk_cb hunkCallback,
            git_diff_line_cb lineCallback,
            IntPtr payload
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_diff_foreach(
            git_diff* diff,
            git_diff_file_cb fileCallback,
            git_diff_binary_cb binaryCallback,
            git_diff_hunk_cb hunkCallback,
            git_diff_line_cb lineCallback,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_diff_foreach(
            git_diff* diff,
            git_diff_file_cb fileCallback,
            git_diff_binary_cb binaryCallback,
            git_diff_hunk_cb hunkCallback,
            git_diff_line_cb lineCallback,
            IntPtr payload
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_diff_find_similar(
            git_diff* diff,
            GitDiffFindOptions options
        );

#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_diff_find_similar(
            git_diff* diff,
            [MarshalUsing(typeof(GitDiffFindOptionsMarshaller))] GitDiffFindOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_diff_num_deltas(git_diff* diff);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_diff_num_deltas(git_diff* diff);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_diff_delta* git_diff_get_delta(
            git_diff* diff,
            UIntPtr idx
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_diff_delta* git_diff_get_delta(
            git_diff* diff,
            UIntPtr idx
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_filter_register(
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            IntPtr gitFilter,
            int priority
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_filter_register(
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            IntPtr gitFilter,
            int priority
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_filter_unregister(
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_filter_unregister(
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_filter_source_mode(git_filter_source* source);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_filter_source_mode(git_filter_source* source);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_features();
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_features();
#endif

        #region git_libgit2_opts

        // Bindings for git_libgit2_opts(int option, ...):
        // Currently only GIT_OPT_GET_SEARCH_PATH and GIT_OPT_SET_SEARCH_PATH are supported,
        // but other overloads could be added using a similar pattern.
        // CallingConvention.Cdecl is used to allow binding the the C varargs signature, and each possible call signature must be enumerated.
        // __argslist was an option, but is an undocumented feature that should likely not be used here.

        // git_libgit2_opts(GIT_OPT_GET_SEARCH_PATH, int level, git_buf *buf)

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_opts(int option, uint level, GitBuf buf);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts(int option, uint level, [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf);
#endif

        // git_libgit2_opts(GIT_OPT_SET_SEARCH_PATH, int level, const char *path)
#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_opts(
            int option,
            uint level,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts(
            int option,
            uint level,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_ENABLE_*, int enabled)
        // git_libgit2_opts(GIT_OPT_SET_OWNER_VALIDATION, int enabled)
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_opts(int option, int enabled);
#else

        // git_libgit2_opts(GIT_OPT_ENABLE_*, int enabled)
        // git_libgit2_opts(GIT_OPT_SET_OWNER_VALIDATION, int enabled)
        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts(int option, int enabled);
#endif

        // git_libgit2_opts(GIT_OPT_SET_USER_AGENT, const char *path)
#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_opts(
            int option,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts(
            int option,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_GET_USER_AGENT, git_buf *buf)
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_opts(int option, GitBuf buf);
#else

        // git_libgit2_opts(GIT_OPT_GET_USER_AGENT, git_buf *buf)
        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts(int option, [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf);
#endif

#if NETFRAMEWORK //-- added by PDW
        // git_libgit2_opts(GIT_OPT_SET_EXTENSIONS, const char **extensions, size_t len)
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_opts(int option, IntPtr extensions, UIntPtr len);
#else
        // git_libgit2_opts(GIT_OPT_SET_EXTENSIONS, const char **extensions, size_t len)
        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts(int option, IntPtr extensions, UIntPtr len);
#endif

#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_GET_EXTENSIONS, git_strarray *out)
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_opts(int option, out GitStrArray extensions);
#else

        // git_libgit2_opts(GIT_OPT_GET_EXTENSIONS, git_strarray *out)
        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts(int option, out GitStrArray extensions);
#endif

#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_GET_OWNER_VALIDATION, int *enabled)
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_libgit2_opts(int option, int* enabled);

#else

        // git_libgit2_opts(GIT_OPT_GET_OWNER_VALIDATION, int *enabled)
        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_libgit2_opts(int option, int* enabled);
#endif

        #endregion

        #region git_libgit2_opts_osxarm64

        // For RID osx-arm64 the calling convention is different: we need to pad out to 8 arguments before varargs
        // (see discussion at https://github.com/dotnet/runtime/issues/48796)

#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_GET_SEARCH_PATH, int level, git_buf *buf)
        [DllImport(
            libgit2,
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "git_libgit2_opts"
        )]
        internal static extern int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            uint level,
            GitBuf buf
        );
#else
        // git_libgit2_opts(GIT_OPT_GET_SEARCH_PATH, int level, git_buf *buf)
        [LibraryImport(libgit2, EntryPoint = "git_libgit2_opts")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            uint level,
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf
        );
#endif

        // git_libgit2_opts(GIT_OPT_SET_SEARCH_PATH, int level, const char *path)
#if NETFRAMEWORK
        [DllImport(
            libgit2,
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "git_libgit2_opts"
        )]
        internal static extern int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            uint level,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path
        );
#else

        [LibraryImport(libgit2, EntryPoint = "git_libgit2_opts")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            uint level,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_ENABLE_*, int enabled)
        // git_libgit2_opts(GIT_OPT_SET_OWNER_VALIDATION, int enabled)
        [DllImport(
            libgit2,
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "git_libgit2_opts"
        )]
        internal static extern int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            int enabled
        );
#else
        // git_libgit2_opts(GIT_OPT_ENABLE_*, int enabled)
        // git_libgit2_opts(GIT_OPT_SET_OWNER_VALIDATION, int enabled)
        [LibraryImport(libgit2, EntryPoint = "git_libgit2_opts")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            int enabled
        );
#endif

        // git_libgit2_opts(GIT_OPT_SET_USER_AGENT, const char *path)
#if NETFRAMEWORK
        [DllImport(
            libgit2,
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "git_libgit2_opts"
        )]
        internal static extern int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path
        );
#else

        [LibraryImport(libgit2, EntryPoint = "git_libgit2_opts")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_GET_USER_AGENT, git_buf *buf)
        [DllImport(
            libgit2,
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "git_libgit2_opts"
        )]
        internal static extern int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            GitBuf buf
        );
#else

        // git_libgit2_opts(GIT_OPT_GET_USER_AGENT, git_buf *buf)
        [LibraryImport(libgit2, EntryPoint = "git_libgit2_opts")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_SET_EXTENSIONS, const char **extensions, size_t len)
        [DllImport(
            libgit2,
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "git_libgit2_opts"
        )]
        internal static extern int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            IntPtr extensions,
            UIntPtr len
        );
#else

        // git_libgit2_opts(GIT_OPT_SET_EXTENSIONS, const char **extensions, size_t len)
        [LibraryImport(libgit2, EntryPoint = "git_libgit2_opts")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            IntPtr extensions,
            UIntPtr len
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_GET_EXTENSIONS, git_strarray *out)
        [DllImport(
            libgit2,
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "git_libgit2_opts"
        )]
        internal static extern int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            out GitStrArray extensions
        );
#else

        // git_libgit2_opts(GIT_OPT_GET_EXTENSIONS, git_strarray *out)
        [LibraryImport(libgit2, EntryPoint = "git_libgit2_opts")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            out GitStrArray extensions
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        // git_libgit2_opts(GIT_OPT_GET_OWNER_VALIDATION, int *enabled)
        [DllImport(
            libgit2,
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "git_libgit2_opts"
        )]
        internal static extern unsafe int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            int* enabled
        );
#else

        // git_libgit2_opts(GIT_OPT_GET_OWNER_VALIDATION, int *enabled)
        [LibraryImport(libgit2, EntryPoint = "git_libgit2_opts")]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_libgit2_opts_osxarm64(
            int option,
            IntPtr nop2,
            IntPtr nop3,
            IntPtr nop4,
            IntPtr nop5,
            IntPtr nop6,
            IntPtr nop7,
            IntPtr nop8,
            int* enabled
        );

#endif

        #endregion

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_graph_ahead_behind(
            out UIntPtr ahead,
            out UIntPtr behind,
            git_repository* repo,
            ref GitOid one,
            ref GitOid two
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_graph_ahead_behind(
            out UIntPtr ahead,
            out UIntPtr behind,
            git_repository* repo,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid one,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid two
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_graph_descendant_of(
            git_repository* repo,
            ref GitOid commit,
            ref GitOid ancestor
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_graph_descendant_of(
            git_repository* repo,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid commit,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid ancestor
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_ignore_add_rule(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string rules
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_ignore_add_rule(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string rules
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_ignore_clear_internal_rules(git_repository* repo);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_ignore_clear_internal_rules(git_repository* repo);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_ignore_path_is_ignored(
            out int ignored,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_ignore_path_is_ignored(
            out int ignored,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_open(
            out git_index* index,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath indexpath);
#else
        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_open(
            out git_index* index,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath indexpath);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_add_bypath(
            git_index* index,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_add_bypath(
            git_index* index,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath path
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_add(git_index* index, git_index_entry* entry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_add(git_index* index, git_index_entry* entry);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_conflict_get(
            out git_index_entry* ancestor,
            out git_index_entry* ours,
            out git_index_entry* theirs,
            git_index* index,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_conflict_get(
            out git_index_entry* ancestor,
            out git_index_entry* ours,
            out git_index_entry* theirs,
            git_index* index,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_conflict_iterator_new(
            out git_index_conflict_iterator* iterator,
            git_index* index
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_conflict_iterator_new(
            out git_index_conflict_iterator* iterator,
            git_index* index
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_conflict_next(
            out git_index_entry* ancestor,
            out git_index_entry* ours,
            out git_index_entry* theirs,
            git_index_conflict_iterator* iterator
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_conflict_next(
            out git_index_entry* ancestor,
            out git_index_entry* ours,
            out git_index_entry* theirs,
            git_index_conflict_iterator* iterator
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_index_conflict_iterator_free(
            git_index_conflict_iterator* iterator
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_index_conflict_iterator_free(
            git_index_conflict_iterator* iterator
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_index_entrycount(git_index* index);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_index_entrycount(git_index* index);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_entry_stage(git_index_entry* indexentry);
#else
        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_entry_stage(git_index_entry* indexentry);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_index_free(git_index* index);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_index_free(git_index* index);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_index_entry* git_index_get_byindex(
            git_index* index,
            UIntPtr n
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_index_entry* git_index_get_byindex(
            git_index* index,
            UIntPtr n
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_index_entry* git_index_get_bypath(
            git_index* index,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path,
            int stage
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_index_entry* git_index_get_bypath(
            git_index* index,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path,
            int stage
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_has_conflicts(git_index* index);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_has_conflicts(git_index* index);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_index_name_entrycount(git_index* handle);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_index_name_entrycount(git_index* handle);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_index_name_entry* git_index_name_get_byindex(
            git_index* handle,
            UIntPtr n
        );

#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_index_name_entry* git_index_name_get_byindex(
            git_index* handle,
            UIntPtr n
        );
#endif

        //Todo
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_read(
            git_index* index,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_remove_bypath(
            git_index* index,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_remove_bypath(
            git_index* index,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_index_reuc_entrycount(git_index* handle);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_index_reuc_entrycount(git_index* handle);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_index_reuc_entry* git_index_reuc_get_byindex(
            git_index* handle,
            UIntPtr n
        );

#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_index_reuc_entry* git_index_reuc_get_byindex(
            git_index* handle,
            UIntPtr n
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_index_reuc_entry* git_index_reuc_get_bypath(
            git_index* handle,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_index_reuc_entry* git_index_reuc_get_bypath(
            git_index* handle,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_write(git_index* index);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_write(git_index* index);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_write_tree(
            out GitOid treeOid,
            git_index* index
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_write_tree(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid treeOid,
            git_index* index
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_write_tree_to(
            out GitOid treeOid,
            git_index* index,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_write_tree_to(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid treeOid,
            git_index* index,
            git_repository* repo
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_read_tree(git_index* index, git_object* tree);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_read_tree(git_index* index, git_object* tree);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_index_clear(git_index* index);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_index_clear(git_index* index);
#endif

        //Todo -- research
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_merge_base_many(
            out GitOid mergeBase,
            git_repository* repo,
            int length,
            [In] GitOid[] input_array
        );

        //Todo
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_merge_base_octopus(
            out GitOid mergeBase,
            git_repository* repo,
            int length,
            [In] GitOid[] input_array
        );

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_annotated_commit_from_ref(
            out git_annotated_commit* annotatedCommit,
            git_repository* repo,
            git_reference* reference
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_annotated_commit_from_ref(
            out git_annotated_commit* annotatedCommit,
            git_repository* repo,
            git_reference* reference
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_annotated_commit_from_fetchhead(
            out git_annotated_commit* annotatedCommit,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string branch_name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string remote_url,
            ref GitOid oid
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_annotated_commit_from_fetchhead(
            out git_annotated_commit* annotatedCommit,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string branch_name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string remote_url,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid oid
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_annotated_commit_from_revspec(
            out git_annotated_commit* annotatedCommit,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string revspec
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_annotated_commit_from_revspec(
            out git_annotated_commit* annotatedCommit,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string revspec
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_annotated_commit_lookup(
            out git_annotated_commit* annotatedCommit,
            git_repository* repo,
            ref GitOid id
        );

#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_annotated_commit_lookup(
            out git_annotated_commit* annotatedCommit,
            git_repository* repo,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_annotated_commit_id(
            git_annotated_commit* annotatedCommit
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_annotated_commit_id(
            git_annotated_commit* annotatedCommit
        );
#endif

#if NETFRAMEWORK //-- added by PDW
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_merge(
            git_repository* repo,
            [In] IntPtr[] their_heads,
            UIntPtr their_heads_len,
            ref GitMergeOpts merge_opts,
            ref GitCheckoutOpts checkout_opts
        );
#else
//TODO -- sort out [in] parameter

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_merge(
            git_repository* repo,
            [In] IntPtr[] their_heads,
            UIntPtr their_heads_len,
            [MarshalUsing(typeof(GitMergeOptsMarshaller))] ref GitMergeOpts merge_opts,
            [MarshalUsing(typeof(GitCheckoutOptsMarshaller))] ref GitCheckoutOpts checkout_opts
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_merge_commits(
            out git_index* index,
            git_repository* repo,
            git_object* our_commit,
            git_object* their_commit,
            ref GitMergeOpts merge_opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_merge_commits(
            out git_index* index,
            git_repository* repo,
            git_object* our_commit,
            git_object* their_commit,
            [MarshalUsing(typeof(GitMergeOptsMarshaller))] ref GitMergeOpts merge_opts
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_merge_analysis(
            out GitMergeAnalysis status_out,
            out GitMergePreference preference_out,
            git_repository* repo,
            [In] IntPtr[] their_heads,
            int their_heads_len
        );
#else
//Todo -- [in] parameter
        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_merge_analysis(
            out GitMergeAnalysis status_out,
            out GitMergePreference preference_out,
            git_repository* repo,
            [In] IntPtr[] their_heads,
            int their_heads_len
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_annotated_commit_free(git_annotated_commit* commit);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_annotated_commit_free(git_annotated_commit* commit);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_message_prettify(
            GitBuf buf,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string message,
            [MarshalAs(UnmanagedType.Bool)] bool strip_comments,
            sbyte comment_char
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_message_prettify(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string message,
            [MarshalAs(UnmanagedType.Bool)] bool strip_comments,
            sbyte comment_char
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_note_create(
            out GitOid noteOid,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string notes_ref,
            git_signature* author,
            git_signature* committer,
            ref GitOid oid,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string note,
            int force
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_note_create(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid noteOid,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string notes_ref,
            git_signature* author,
            git_signature* committer,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid oid,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string note,
            int force
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_note_free(git_note* note);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_note_free(git_note* note);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_note_message(git_note* note);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_note_message(git_note* note);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_note_id(git_note* note);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_note_id(git_note* note);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_note_read(
            out git_note* note,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string notes_ref,
            ref GitOid oid
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_note_read(
            out git_note* note,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string notes_ref,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid oid
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_note_remove(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string notes_ref,
            git_signature* author,
            git_signature* committer,
            ref GitOid oid
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_note_remove(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string notes_ref,
            git_signature* author,
            git_signature* committer,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid oid
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_note_default_ref(
            GitBuf notes_ref,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_note_default_ref(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf notes_ref,
            git_repository* repo
        );
#endif

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_note_foreach_cb(
            ref GitOid blob_id,
            ref GitOid annotated_object_id,
            IntPtr payload
        );

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_note_foreach(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string notes_ref,
            git_note_foreach_cb cb,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_note_foreach(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string notes_ref,
            git_note_foreach_cb cb,
            IntPtr payload
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_odb_add_backend(
            git_odb* odb,
            IntPtr backend,
            int priority
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_odb_add_backend(
            git_odb* odb,
            IntPtr backend,
            int priority
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr git_odb_backend_malloc(IntPtr backend, UIntPtr len);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial IntPtr git_odb_backend_malloc(IntPtr backend, UIntPtr len);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_odb_exists(git_odb* odb, ref GitOid id);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_odb_exists(git_odb* odb, [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id);
#endif

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_odb_foreach_cb(IntPtr id, IntPtr payload);


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_odb_foreach(
            git_odb* odb,
            git_odb_foreach_cb cb,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_odb_foreach(
            git_odb* odb,
            git_odb_foreach_cb cb,
            IntPtr payload
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_odb_open_wstream(
            out git_odb_stream* stream,
            git_odb* odb,
            long size,
            GitObjectType type
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_odb_open_wstream(
            out git_odb_stream* stream,
            git_odb* odb,
            long size,
            GitObjectType type
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_odb_free(git_odb* odb);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_odb_free(git_odb* odb);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_odb_read_header(
            out UIntPtr len_out,
            out GitObjectType type,
            git_odb* odb,
            ref GitOid id
        );

#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_odb_read_header(
            out UIntPtr len_out,
            out GitObjectType type,
            git_odb* odb,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_object_free(git_object* obj);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_object_free(git_object* obj);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_odb_stream_write(
            git_odb_stream* Stream,
            IntPtr Buffer,
            UIntPtr len
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_odb_stream_write(
            git_odb_stream* Stream,
            IntPtr Buffer,
            UIntPtr len
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_odb_stream_finalize_write(
            out GitOid id,
            git_odb_stream* stream
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_odb_stream_finalize_write(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid id,
            git_odb_stream* stream
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_odb_stream_free(git_odb_stream* stream);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_odb_stream_free(git_odb_stream* stream);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_odb_write(
            out GitOid id,
            git_odb* odb,
            byte* data,
            UIntPtr len,
            GitObjectType type
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_odb_write(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid id,
            git_odb* odb,
            byte* data,
            UIntPtr len,
            GitObjectType type
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_object_id(git_object* obj);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_object_id(git_object* obj);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_object_lookup(
            out git_object* obj,
            git_repository* repo,
            ref GitOid id,
            GitObjectType type
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_object_lookup(
            out git_object* obj,
            git_repository* repo,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id,
            GitObjectType type
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_object_peel(
            out git_object* peeled,
            git_object* obj,
            GitObjectType type
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_object_peel(
            out git_object* peeled,
            git_object* obj,
            GitObjectType type
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_object_short_id(GitBuf buf, git_object* obj);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_object_short_id([MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf, git_object* obj);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe GitObjectType git_object_type(git_object* obj);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial GitObjectType git_object_type(git_object* obj);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_patch_from_diff(
            out git_patch* patch,
            git_diff* diff,
            UIntPtr idx
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_patch_from_diff(
            out git_patch* patch,
            git_diff* diff,
            UIntPtr idx
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_patch_print(
            git_patch* patch,
            git_diff_line_cb print_cb,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_patch_print(
            git_patch* patch,
            git_diff_line_cb print_cb,
            IntPtr payload
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_patch_line_stats(
            out UIntPtr total_context,
            out UIntPtr total_additions,
            out UIntPtr total_deletions,
            git_patch* patch
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_patch_line_stats(
            out UIntPtr total_context,
            out UIntPtr total_additions,
            out UIntPtr total_deletions,
            git_patch* patch
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_patch_free(git_patch* patch);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_patch_free(git_patch* patch);
#endif


        /* Push network progress notification function */
        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_push_transfer_progress(
            uint current,
            uint total,
            UIntPtr bytes,
            IntPtr payload
        );

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_packbuilder_progress(
            int stage,
            uint current,
            uint total,
            IntPtr payload
        );

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_packbuilder_free(git_packbuilder* packbuilder);

#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_packbuilder_free(git_packbuilder* packbuilder);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_packbuilder_insert(
            git_packbuilder* packbuilder,
            ref GitOid id,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_packbuilder_insert(
            git_packbuilder* packbuilder,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_packbuilder_insert_commit(
            git_packbuilder* packbuilder,
            ref GitOid id
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_packbuilder_insert_commit(
            git_packbuilder* packbuilder,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_packbuilder_insert_recur(
            git_packbuilder* packbuilder,
            ref GitOid id,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_packbuilder_insert_recur(
            git_packbuilder* packbuilder,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_packbuilder_insert_tree(
            git_packbuilder* packbuilder,
            ref GitOid id
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_packbuilder_insert_tree(
            git_packbuilder* packbuilder,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_packbuilder_new(
            out git_packbuilder* packbuilder,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_packbuilder_new(
            out git_packbuilder* packbuilder,
            git_repository* repo
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_packbuilder_object_count(
            git_packbuilder* packbuilder
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_packbuilder_object_count(
            git_packbuilder* packbuilder
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe uint git_packbuilder_set_threads(
            git_packbuilder* packbuilder,
            uint numThreads
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial uint git_packbuilder_set_threads(
            git_packbuilder* packbuilder,
            uint numThreads
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_packbuilder_write(
            git_packbuilder* packbuilder,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath path,
            uint mode,
            IntPtr progressCallback,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_packbuilder_write(
            git_packbuilder* packbuilder,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath path,
            uint mode,
            IntPtr progressCallback,
            IntPtr payload
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_packbuilder_written(git_packbuilder* packbuilder);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_packbuilder_written(git_packbuilder* packbuilder);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_create(
            out git_reference* reference,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            ref GitOid oid,
            [MarshalAs(UnmanagedType.Bool)] bool force,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string log_message
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_create(
            out git_reference* reference,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid oid,
            [MarshalAs(UnmanagedType.Bool)] bool force,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string log_message
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_symbolic_create(
            out git_reference* reference,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string target,
            [MarshalAs(UnmanagedType.Bool)] bool force,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string log_message
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_symbolic_create(
            out git_reference* reference,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string target,
            [MarshalAs(UnmanagedType.Bool)] bool force,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string log_message
        );
#endif


        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int ref_glob_callback(IntPtr reference_name, IntPtr payload);

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_foreach_glob(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string glob,
            ref_glob_callback callback,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_foreach_glob(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string glob,
            ref_glob_callback callback,
            IntPtr payload
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_reference_free(git_reference* reference);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_reference_free(git_reference* reference);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_reference_is_valid_name(
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string refname
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_reference_is_valid_name(
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string refname
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_list(
            out GitStrArray array,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_list(
            out GitStrArray array,
            git_repository* repo
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_lookup(
            out git_reference* reference,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_lookup(
            out git_reference* reference,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_reference_name(git_reference* reference);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_reference_name(git_reference* reference);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_remove(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_remove(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_reference_target(git_reference* reference);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_reference_target(git_reference* reference);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_rename(
            out git_reference* ref_out,
            git_reference* reference,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string newName,
            [MarshalAs(UnmanagedType.Bool)] bool force,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string log_message
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_rename(
            out git_reference* ref_out,
            git_reference* reference,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string newName,
            [MarshalAs(UnmanagedType.Bool)] bool force,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string log_message
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_set_target(
            out git_reference* ref_out,
            git_reference* reference,
            ref GitOid id,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string log_message
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_set_target(
            out git_reference* ref_out,
            git_reference* reference,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string log_message
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_symbolic_set_target(
            out git_reference* ref_out,
            git_reference* reference,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string target,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string log_message
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_symbolic_set_target(
            out git_reference* ref_out,
            git_reference* reference,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string target,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string log_message
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_reference_symbolic_target(
            git_reference* reference
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_reference_symbolic_target(
            git_reference* reference
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe GitReferenceType git_reference_type(git_reference* reference);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial GitReferenceType git_reference_type(git_reference* reference);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reference_ensure_log(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string refname
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reference_ensure_log(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string refname
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_reflog_free(git_reflog* reflog);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_reflog_free(git_reflog* reflog);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reflog_read(
            out git_reflog* ref_out,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reflog_read(
            out git_reflog* ref_out,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_reflog_entrycount(git_reflog* reflog);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_reflog_entrycount(git_reflog* reflog);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_reflog_entry* git_reflog_entry_byindex(
            git_reflog* reflog,
            UIntPtr idx
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_reflog_entry* git_reflog_entry_byindex(
            git_reflog* reflog,
            UIntPtr idx
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_reflog_entry_id_old(git_reflog_entry* entry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_reflog_entry_id_old(git_reflog_entry* entry);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_reflog_entry_id_new(git_reflog_entry* entry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_reflog_entry_id_new(git_reflog_entry* entry);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_signature* git_reflog_entry_committer(
            git_reflog_entry* entry
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_signature* git_reflog_entry_committer(
            git_reflog_entry* entry
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_reflog_entry_message(git_reflog_entry* entry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_reflog_entry_message(git_reflog_entry* entry);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_refspec_transform(
            GitBuf buf,
            IntPtr refspec,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_refspec_transform(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            IntPtr refspec,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_refspec_rtransform(
            GitBuf buf,
            IntPtr refspec,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_refspec_rtransform(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            IntPtr refspec,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern string git_refspec_string(IntPtr refSpec);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static partial string git_refspec_string(IntPtr refSpec);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern RefSpecDirection git_refspec_direction(IntPtr refSpec);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial RefSpecDirection git_refspec_direction(IntPtr refSpec);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern string git_refspec_dst(IntPtr refSpec);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static partial string git_refspec_dst(IntPtr refSpec);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern string git_refspec_src(IntPtr refspec);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static partial string git_refspec_src(IntPtr refspec);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern bool git_refspec_force(IntPtr refSpec);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_refspec_force(IntPtr refSpec);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern bool git_refspec_src_matches(
            IntPtr refspec,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string reference
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_refspec_src_matches(
            IntPtr refspec,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string reference
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern bool git_refspec_dst_matches(
            IntPtr refspec,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string reference
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_refspec_dst_matches(
            IntPtr refspec,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string reference
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_autotag(git_remote* remote);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_autotag(git_remote* remote);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_connect(
            git_remote* remote,
            GitDirection direction,
            ref GitRemoteCallbacks callbacks,
            ref GitProxyOptions proxy_options,
            ref GitStrArray custom_headers
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_connect(
            git_remote* remote,
            GitDirection direction,
            [MarshalUsing(typeof(GitRemoteCallbacksMarshaller))] ref GitRemoteCallbacks callbacks,
            [MarshalUsing(typeof(GitProxyOptionsMarshaller))] ref GitProxyOptions proxy_options,
            ref GitStrArray custom_headers
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_create(
            out git_remote* remote,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string url
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_create(
            out git_remote* remote,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string url
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_create_anonymous(
            out git_remote* remote,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string url
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_create_anonymous(
            out git_remote* remote,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string url
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_create_with_fetchspec(
            out git_remote* remote,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string url,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string refspec
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_create_with_fetchspec(
            out git_remote* remote,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string url,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string refspec
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_delete(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_delete(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_fetch(
            git_remote* remote,
            ref GitStrArray refspecs,
            GitFetchOptions fetch_opts,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string log_message
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_fetch(
            git_remote* remote,
            ref GitStrArray refspecs,
            [MarshalUsing(typeof(GitFetchOptionsMarshaller))] GitFetchOptions fetch_opts,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string log_message
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_remote_free(git_remote* remote);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_remote_free(git_remote* remote);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_get_fetch_refspecs(
            out GitStrArray array,
            git_remote* remote
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_get_fetch_refspecs(
            out GitStrArray array,
            git_remote* remote
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_refspec* git_remote_get_refspec(
            git_remote* remote,
            UIntPtr n
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_refspec* git_remote_get_refspec(
            git_remote* remote,
            UIntPtr n
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_get_push_refspecs(
            out GitStrArray array,
            git_remote* remote
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_get_push_refspecs(
            out GitStrArray array,
            git_remote* remote
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_push(
            git_remote* remote,
            ref GitStrArray refSpecs,
            GitPushOptions opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_push(
            git_remote* remote,
            ref GitStrArray refSpecs,
            [MarshalUsing(typeof(GitPushOptionsMarshaller))] GitPushOptions opts
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_remote_refspec_count(git_remote* remote);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_remote_refspec_count(git_remote* remote);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_set_url(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string remote,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string url
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_set_url(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string remote,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string url
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_add_fetch(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string remote,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string url
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_add_fetch(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string remote,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string url
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_set_pushurl(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string remote,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string url
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_set_pushurl(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string remote,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string url
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_add_push(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string remote,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string url
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_add_push(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string remote,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string url
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_remote_is_valid_name(
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string remote_name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_remote_is_valid_name(
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string remote_name
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_list(
            out GitStrArray array,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_list(
            out GitStrArray array,
            git_repository* repo
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_lookup(
            out git_remote* remote,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_lookup(
            out git_remote* remote,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_remote_ls(
            out git_remote_head** heads,
            out UIntPtr size,
            git_remote* remote
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_remote_ls(
            out git_remote_head** heads,
            out UIntPtr size,
            git_remote* remote
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_remote_name(git_remote* remote);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_remote_name(git_remote* remote);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_remote_url(git_remote* remote);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_remote_url(git_remote* remote);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_remote_pushurl(git_remote* remote);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_remote_pushurl(git_remote* remote);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_remote_set_autotag(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            TagFetchMode option
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_remote_set_autotag(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            TagFetchMode option
        );
#endif


        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int remote_progress_callback(IntPtr str, int len, IntPtr data);

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int remote_completion_callback(RemoteCompletionType type, IntPtr data);

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int remote_update_tips_callback(
            IntPtr refName,
            ref GitOid oldId,
            ref GitOid newId,
            IntPtr data
        );

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int push_negotiation_callback(
            IntPtr updates,
            UIntPtr len,
            IntPtr payload
        );

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int push_update_reference_callback(
            IntPtr refName,
            IntPtr status,
            IntPtr data
        );

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_repository_discover(
            GitBuf buf,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath start_path,
            [MarshalAs(UnmanagedType.Bool)] bool across_fs,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath ceiling_dirs
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_repository_discover(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath start_path,
            [MarshalAs(UnmanagedType.Bool)] bool across_fs,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath ceiling_dirs
        );
#endif


        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_repository_fetchhead_foreach_cb(
            IntPtr remote_name,
            IntPtr remote_url,
            ref GitOid oid,
            [MarshalAs(UnmanagedType.Bool)] bool is_merge,
            IntPtr payload
        );

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_fetchhead_foreach(
            git_repository* repo,
            git_repository_fetchhead_foreach_cb cb,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_fetchhead_foreach(
            git_repository* repo,
            git_repository_fetchhead_foreach_cb cb,
            IntPtr payload
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_repository_free(git_repository* repo);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_repository_free(git_repository* repo);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_repository_head_detached(IntPtr repo);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_repository_head_detached(IntPtr repo);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_repository_head_unborn(IntPtr repo);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_repository_head_unborn(IntPtr repo);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_ident(
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
            )]
                out string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
            )]
                out string email,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_ident(
            [MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] out string name,
            [MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] out string email,
            git_repository* repo
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_index(
            out git_index* index,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_index(
            out git_index* index,
            git_repository* repo
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_init_ext(
            out git_repository* repository,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath path,
            GitRepositoryInitOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_init_ext(
            out git_repository* repository,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath path,
            [MarshalUsing(typeof(GitRepositoryInitOptionsMarshaller))] GitRepositoryInitOptions options
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_repository_is_bare(IntPtr handle);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_repository_is_bare(IntPtr handle);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_repository_is_shallow(IntPtr repo);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_repository_is_shallow(IntPtr repo);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_state_cleanup(git_repository* repo);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_state_cleanup(git_repository* repo);
#endif

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_repository_mergehead_foreach_cb(ref GitOid oid, IntPtr payload);

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_mergehead_foreach(
            git_repository* repo,
            git_repository_mergehead_foreach_cb cb,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_mergehead_foreach(
            git_repository* repo,
            git_repository_mergehead_foreach_cb cb,
            IntPtr payload
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_message(
            GitBuf buf,
            git_repository* repository
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_message(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            git_repository* repository
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_new(out git_repository* repo);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_new(out git_repository* repo);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_odb(
            out git_odb* odb,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_odb(
            out git_odb* odb,
            git_repository* repo
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_open(
            out git_repository* repository,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_open(
            out git_repository* repository,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath path
        );
#endif



#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_open_ext(
            out git_repository* repository,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath path,
            RepositoryOpenFlags flags,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath ceilingDirs
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_open_ext(
            out git_repository* repository,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath path,
            RepositoryOpenFlags flags,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath ceilingDirs
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxFilePathNoCleanupMarshaler)
        )]
        internal static extern unsafe FilePath git_repository_path(git_repository* repository);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxFilePathNoCleanupMarshaller))] internal static unsafe partial FilePath git_repository_path(git_repository* repository);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_set_config(
            git_repository* repository,
            git_config* config
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_set_config(
            git_repository* repository,
            git_config* config
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_set_ident(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string email
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_set_ident(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string email
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_set_index(
            git_repository* repository,
            git_index* index
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_set_index(
            git_repository* repository,
            git_index* index
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_set_workdir(
            git_repository* repository,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath workdir,
            [MarshalAs(UnmanagedType.Bool)] bool update_gitlink
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_set_workdir(
            git_repository* repository,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath workdir,
            [MarshalAs(UnmanagedType.Bool)] bool update_gitlink
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_set_head_detached(
            git_repository* repo,
            ref GitOid commitish
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_set_head_detached(
            git_repository* repo,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid commitish
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_set_head_detached_from_annotated(
            git_repository* repo,
            git_annotated_commit* commit
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_set_head_detached_from_annotated(
            git_repository* repo,
            git_annotated_commit* commit
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_set_head(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string refname
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_set_head(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string refname
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_state(git_repository* repository);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_state(git_repository* repository);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxFilePathNoCleanupMarshaler)
        )]
        internal static extern unsafe FilePath git_repository_workdir(git_repository* repository);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxFilePathNoCleanupMarshaller))] internal static unsafe partial FilePath git_repository_workdir(git_repository* repository);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxFilePathNoCleanupMarshaler)
        )]
        internal static extern FilePath git_repository_workdir(IntPtr repository);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxFilePathNoCleanupMarshaller))] internal static partial FilePath git_repository_workdir(IntPtr repository);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_reset(
            git_repository* repo,
            git_object* target,
            ResetMode reset_type,
            ref GitCheckoutOpts opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_reset(
            git_repository* repo,
            git_object* target,
            ResetMode reset_type,
            [MarshalUsing(typeof(GitCheckoutOptsMarshaller))] ref GitCheckoutOpts opts
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revert(
            git_repository* repo,
            git_object* commit,
            GitRevertOpts opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revert(
            git_repository* repo,
            git_object* commit,
            [MarshalUsing(typeof(GitRevertOptsMarshaller))] GitRevertOpts opts
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revert_commit(
            out git_index* index,
            git_repository* repo,
            git_object* revert_commit,
            git_object* our_commit,
            uint mainline,
            ref GitMergeOpts opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revert_commit(
            out git_index* index,
            git_repository* repo,
            git_object* revert_commit,
            git_object* our_commit,
            uint mainline,
            [MarshalUsing(typeof(GitMergeOptsMarshaller))] ref GitMergeOpts opts
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revparse_ext(
            out git_object* obj,
            out git_reference* reference,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string spec
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revparse_ext(
            out git_object* obj,
            out git_reference* reference,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string spec
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_revwalk_free(git_revwalk* walker);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_revwalk_free(git_revwalk* walker);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revwalk_hide(
            git_revwalk* walker,
            ref GitOid commit_id
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revwalk_hide(
            git_revwalk* walker,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid commit_id
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revwalk_new(
            out git_revwalk* walker,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revwalk_new(
            out git_revwalk* walker,
            git_repository* repo
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revwalk_next(out GitOid id, git_revwalk* walker);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revwalk_next([MarshalUsing(typeof(GitOidMarshaller))] out GitOid id, git_revwalk* walker);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revwalk_push(git_revwalk* walker, ref GitOid id);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revwalk_push(git_revwalk* walker, [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revwalk_reset(git_revwalk* walker);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revwalk_reset(git_revwalk* walker);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revwalk_sorting(
            git_revwalk* walk,
            CommitSortStrategies sort
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revwalk_sorting(
            git_revwalk* walk,
            CommitSortStrategies sort
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_revwalk_simplify_first_parent(git_revwalk* walk);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_revwalk_simplify_first_parent(git_revwalk* walk);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_signature_free(git_signature* signature);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_signature_free(git_signature* signature);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_signature_new(
            out git_signature* signature,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string email,
            long time,
            int offset
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_signature_new(
            out git_signature* signature,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string email,
            long time,
            int offset
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_signature_now(
            out git_signature* signature,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string email
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_signature_now(
            out git_signature* signature,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string email
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_signature_dup(
            out git_signature* dest,
            git_signature* sig
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_signature_dup(
            out git_signature* dest,
            git_signature* sig
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_stash_save(
            out GitOid id,
            git_repository* repo,
            git_signature* stasher,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string message,
            StashModifiers flags
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_stash_save(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid id,
            git_repository* repo,
            git_signature* stasher,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string message,
            StashModifiers flags
        );
#endif


        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_stash_cb(
            UIntPtr index,
            IntPtr message,
            ref GitOid stash_id,
            IntPtr payload
        );

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_stash_foreach(
            git_repository* repo,
            git_stash_cb callback,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_stash_foreach(
            git_repository* repo,
            git_stash_cb callback,
            IntPtr payload
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_stash_drop(git_repository* repo, UIntPtr index);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_stash_drop(git_repository* repo, UIntPtr index);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_stash_apply(
            git_repository* repo,
            UIntPtr index,
            GitStashApplyOpts opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_stash_apply(
            git_repository* repo,
            UIntPtr index,
            [MarshalUsing(typeof(GitStashApplyOptsMarshaller))] GitStashApplyOpts opts
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_stash_pop(
            git_repository* repo,
            UIntPtr index,
            GitStashApplyOpts opts
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_stash_pop(
            git_repository* repo,
            UIntPtr index,
            [MarshalUsing(typeof(GitStashApplyOptsMarshaller))] GitStashApplyOpts opts
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_status_file(
            out FileStatus statusflags,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath filepath
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_status_file(
            out FileStatus statusflags,
            git_repository* repo,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath filepath
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_status_list_new(
            out git_status_list* git_status_list,
            git_repository* repo,
            GitStatusOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_status_list_new(
            out git_status_list* git_status_list,
            git_repository* repo,
            [MarshalUsing(typeof(GitStatusOptionsMarshaller))] GitStatusOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_status_list_entrycount(git_status_list* statusList);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_status_list_entrycount(git_status_list* statusList);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_status_entry* git_status_byindex(
            git_status_list* list,
            UIntPtr idx
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_status_entry* git_status_byindex(
            git_status_list* list,
            UIntPtr idx
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_status_list_free(git_status_list* statusList);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_status_list_free(git_status_list* statusList);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void git_strarray_free(ref GitStrArray array);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial void git_strarray_free(ref GitStrArray array);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_submodule_lookup(
            out git_submodule* reference,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_submodule_lookup(
            out git_submodule* reference,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_submodule_resolve_url(
            GitBuf buf,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string url
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_submodule_resolve_url(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf buf,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string url
        );
#endif


        //Todo
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_submodule_update(
            git_submodule* sm,
            [MarshalAs(UnmanagedType.Bool)] bool init,
            ref GitSubmoduleUpdateOptions submoduleUpdateOptions
        );

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int submodule_callback(IntPtr sm, IntPtr name, IntPtr payload);

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_submodule_foreach(
            git_repository* repo,
            submodule_callback callback,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_submodule_foreach(
            git_repository* repo,
            submodule_callback callback,
            IntPtr payload
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_submodule_add_to_index(
            git_submodule* submodule,
            [MarshalAs(UnmanagedType.Bool)] bool write_index
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_submodule_add_to_index(
            git_submodule* submodule,
            [MarshalAs(UnmanagedType.Bool)] bool write_index
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_submodule_free(git_submodule* submodule);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_submodule_free(git_submodule* submodule);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_submodule_path(git_submodule* submodule);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_submodule_path(git_submodule* submodule);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_submodule_url(git_submodule* submodule);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_submodule_url(git_submodule* submodule);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_submodule_index_id(git_submodule* submodule);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_submodule_index_id(git_submodule* submodule);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_submodule_head_id(git_submodule* submodule);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_submodule_head_id(git_submodule* submodule);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_submodule_wd_id(git_submodule* submodule);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_submodule_wd_id(git_submodule* submodule);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe SubmoduleIgnore git_submodule_ignore(
            git_submodule* submodule
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial SubmoduleIgnore git_submodule_ignore(
            git_submodule* submodule
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe SubmoduleUpdate git_submodule_update_strategy(
            git_submodule* submodule
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial SubmoduleUpdate git_submodule_update_strategy(
            git_submodule* submodule
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe SubmoduleRecurse git_submodule_fetch_recurse_submodules(
            git_submodule* submodule
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial SubmoduleRecurse git_submodule_fetch_recurse_submodules(
            git_submodule* submodule
        );
#endif

        //Todo
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_submodule_reload(
            git_submodule* submodule,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_submodule_status(
            out SubmoduleStatus status,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictFilePathMarshaler)
            )]
                FilePath name,
            GitSubmoduleIgnore ignore
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_submodule_status(
            out SubmoduleStatus status,
            git_repository* repo,
            [MarshalUsing(typeof(StrictFilePathMarshaller))] FilePath name,
            GitSubmoduleIgnore ignore
        );
#endif


        //Todo
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_submodule_init(
            git_submodule* submodule,
            [MarshalAs(UnmanagedType.Bool)] bool overwrite
        );

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_tag_annotation_create(
            out GitOid oid,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            git_object* target,
            git_signature* signature,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string message
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_tag_annotation_create(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid oid,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            git_object* target,
            git_signature* signature,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string message
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_tag_create(
            out GitOid oid,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            git_object* target,
            git_signature* signature,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string message,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_tag_create(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid oid,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            git_object* target,
            git_signature* signature,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string message,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_tag_create_lightweight(
            out GitOid oid,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            git_object* target,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_tag_create_lightweight(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid oid,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            git_object* target,
            [MarshalAs(UnmanagedType.Bool)] bool force
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_tag_delete(
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string tagName
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_tag_delete(
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string tagName
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_tag_list(out GitStrArray array, git_repository* repo);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_tag_list(out GitStrArray array, git_repository* repo);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_tag_message(git_object* tag);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_tag_message(git_object* tag);
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_tag_name(git_object* tag);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_tag_name(git_object* tag);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_signature* git_tag_tagger(git_object* tag);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_signature* git_tag_tagger(git_object* tag);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_tag_target_id(git_object* tag);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_tag_target_id(git_object* tag);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe GitObjectType git_tag_target_type(git_object* tag);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial GitObjectType git_tag_target_type(git_object* tag);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_init();
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_init();
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_libgit2_shutdown();
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_libgit2_shutdown();
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_openssl_set_locking();
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_openssl_set_locking();
#endif

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void git_trace_cb(LogLevel level, IntPtr message);

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_trace_set(LogLevel level, git_trace_cb trace_cb);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_trace_set(LogLevel level, git_trace_cb trace_cb);
#endif


        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_transfer_progress_callback(
            ref GitTransferProgress stats,
            IntPtr payload
        );

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int git_transport_cb(out IntPtr transport, IntPtr remote, IntPtr payload);

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal unsafe delegate int git_transport_certificate_check_cb(
            git_certificate* cert,
            int valid,
            IntPtr hostname,
            IntPtr payload
        );

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_transport_register(
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string prefix,
            IntPtr transport_cb,
            IntPtr payload
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_transport_register(
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string prefix,
            IntPtr transport_cb,
            IntPtr payload
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_transport_smart(
            out IntPtr transport,
            IntPtr remote,
            IntPtr definition
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_transport_smart(
            out IntPtr transport,
            IntPtr remote,
            IntPtr definition
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_transport_smart_certificate_check(
            IntPtr transport,
            IntPtr cert,
            int valid,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string hostname
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_transport_smart_certificate_check(
            IntPtr transport,
            IntPtr cert,
            int valid,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string hostname
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_transport_smart_credentials(
            out IntPtr cred_out,
            IntPtr transport,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string user,
            int methods
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_transport_smart_credentials(
            out IntPtr cred_out,
            IntPtr transport,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string user,
            int methods
        );
#endif


#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_transport_unregister(
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string prefix
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_transport_unregister(
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string prefix
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe uint git_tree_entry_filemode(git_tree_entry* entry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial uint git_tree_entry_filemode(git_tree_entry* entry);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_tree_entry* git_tree_entry_byindex(
            git_object* tree,
            UIntPtr idx
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_tree_entry* git_tree_entry_byindex(
            git_object* tree,
            UIntPtr idx
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_tree_entry_bypath(
            out git_tree_entry* tree,
            git_object* root,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string treeentry_path
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_tree_entry_bypath(
            out git_tree_entry* tree,
            git_object* root,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string treeentry_path
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_tree_entry_free(git_tree_entry* treeEntry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_tree_entry_free(git_tree_entry* treeEntry);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe git_oid* git_tree_entry_id(git_tree_entry* entry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial git_oid* git_tree_entry_id(git_tree_entry* entry);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(
            UnmanagedType.CustomMarshaler,
            MarshalCookie = UniqueId.UniqueIdentifier,
            MarshalTypeRef = typeof(LaxUtf8NoCleanupMarshaler)
        )]
        internal static extern unsafe string git_tree_entry_name(git_tree_entry* entry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        [return: MarshalUsing(typeof(LaxUtf8NoCleanupMarshaller))] internal static unsafe partial string git_tree_entry_name(git_tree_entry* entry);
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe GitObjectType git_tree_entry_type(git_tree_entry* entry);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial GitObjectType git_tree_entry_type(git_tree_entry* entry);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe UIntPtr git_tree_entrycount(git_object* tree);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial UIntPtr git_tree_entrycount(git_object* tree);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_treebuilder_new(
            out git_treebuilder* builder,
            git_repository* repo,
            IntPtr src
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_treebuilder_new(
            out git_treebuilder* builder,
            git_repository* repo,
            IntPtr src
        );
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_treebuilder_insert(
            IntPtr entry_out,
            git_treebuilder* builder,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string treeentry_name,
            ref GitOid id,
            uint attributes
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_treebuilder_insert(
            IntPtr entry_out,
            git_treebuilder* builder,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string treeentry_name,
            [MarshalUsing(typeof(GitOidMarshaller))] ref GitOid id,
            uint attributes
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_treebuilder_write(
            out GitOid id,
            git_treebuilder* bld
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_treebuilder_write(
            [MarshalUsing(typeof(GitOidMarshaller))] out GitOid id,
            git_treebuilder* bld
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_treebuilder_free(git_treebuilder* bld);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_treebuilder_free(git_treebuilder* bld);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_blob_is_binary(git_object* blob);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_blob_is_binary(git_object* blob);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_cherrypick(
            git_repository* repo,
            git_object* commit,
            GitCherryPickOptions options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_cherrypick(
            git_repository* repo,
            git_object* commit,
            [MarshalUsing(typeof(GitCherryPickOptionsMarshaller))] GitCherryPickOptions options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_cherrypick_commit(
            out git_index* index,
            git_repository* repo,
            git_object* cherrypick_commit,
            git_object* our_commit,
            uint mainline,
            ref GitMergeOpts options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_cherrypick_commit(
            out git_index* index,
            git_repository* repo,
            git_object* cherrypick_commit,
            git_object* our_commit,
            uint mainline,
            [MarshalUsing(typeof(GitMergeOptsMarshaller))] ref GitMergeOpts options
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int git_transaction_commit(IntPtr txn);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int git_transaction_commit(IntPtr txn);
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void git_transaction_free(IntPtr txn);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial void git_transaction_free(IntPtr txn);
#endif

        //Todo
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int url_resolve_callback(
            IntPtr url_resolved,
            IntPtr url,
            int direction,
            IntPtr payload
        );

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe void git_worktree_free(git_worktree* worktree);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial void git_worktree_free(git_worktree* worktree);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_worktree_lookup(
            out git_worktree* reference,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_worktree_lookup(
            out git_worktree* reference,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_worktree_list(
            out GitStrArray array,
            git_repository* repo
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_worktree_list(
            out GitStrArray array,
            git_repository* repo
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_repository_open_from_worktree(
            out git_repository* repository,
            git_worktree* worktree
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_repository_open_from_worktree(
            out git_repository* repository,
            git_worktree* worktree
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_worktree_is_locked(
            GitBuf reason,
            git_worktree* worktree
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_worktree_is_locked(
            [MarshalUsing(typeof(GitBufMarshaller))] GitBuf reason,
            git_worktree* worktree
        );
#endif

#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_worktree_validate(git_worktree* worktree);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_worktree_validate(git_worktree* worktree);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_worktree_lock(
            git_worktree* worktree,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string reason
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_worktree_lock(
            git_worktree* worktree,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string reason
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_worktree_unlock(git_worktree* worktree);
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_worktree_unlock(git_worktree* worktree);
#endif

#if NETFRAMEWORK
        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_worktree_add(
            out git_worktree* reference,
            git_repository* repo,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string name,
            [MarshalAs(
                UnmanagedType.CustomMarshaler,
                MarshalCookie = UniqueId.UniqueIdentifier,
                MarshalTypeRef = typeof(StrictUtf8Marshaler)
            )]
                string path,
            git_worktree_add_options options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_worktree_add(
            out git_worktree* reference,
            git_repository* repo,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string name,
            [MarshalUsing(typeof(StrictUtf8Marshaller))] string path,
            [MarshalUsing(typeof(GitWorktreeAddOptionsMarshaller))] git_worktree_add_options options
        );
#endif


#if NETFRAMEWORK //-- added by PDW

        [DllImport(libgit2, CallingConvention = CallingConvention.Cdecl)]
        internal static extern unsafe int git_worktree_prune(
            git_worktree* worktree,
            git_worktree_prune_options options
        );
#else

        [LibraryImport(libgit2)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe partial int git_worktree_prune(
            git_worktree* worktree,
            [MarshalUsing(typeof(GitWorktreePruneOptionsMarshaller))] git_worktree_prune_options options
        );
#endif

    }
}
