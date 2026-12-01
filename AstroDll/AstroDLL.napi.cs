// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore;
using RnoSoft.AstroCore.Links;
using System.Buffers;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    public static unsafe partial class AstroDLL
    {
        private readonly static Lock _s_lock = new();

        private static Mode _mode = Mode.Unknown;
        private static string _websiteDatabaseDirectory = "";
        private static string _logDirectory = "";
        private static string _site = "";
        private static FileStream? _buildInfo = null;
        private static Links _linksExternal = Links.NullLinksExternal;
        private static Links _linksInternal = Links.NullLinksInternal;

        #region Initialisation

        [UnmanagedCallersOnly(EntryPoint = "napi_register_module_v1", CallConvs = [typeof(CallConvCdecl)])]
        public static nint Init(nint env, nint exports)
        {
            try
            {
                napi_status status;
                ReadOnlySpan<byte> name;

                NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), ResolveDllImport);
                
                name = "start"u8;
                status = RegisterFunction(env, exports, name, &Start);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "end"u8;
                RegisterFunction(env, exports, name, &End);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "getExternalLink"u8;
                RegisterFunction(env, exports, name, &GetExternalLink);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "getInternalLink"u8;
                RegisterFunction(env, exports, name, &GetInternalLink);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "buildInfoWrite"u8;
                RegisterFunction(env, exports, name, &BuildInfoWrite);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                return exports;

            RegisterFunctionFailed:
                string message = $"AstroDll.RegisterFunction(...): register function failed; name = '{Constants.UTF8Encoding.GetString(name)}'; napi_status: '{status}'.";
                ThrowErrorBackToNode(env, message);
                return exports;
            }

            catch (Exception ex)
            {
                ThrowErrorBackToNode(env, $"AstroDll.Init(...): unhandled exception; '{ex}.");
                return exports;
            }
        }

        private static napi_status RegisterFunction(nint env, nint exports, ReadOnlySpan<byte> name, delegate* unmanaged[Cdecl]<nint, nint, nint> callback)
        {
            napi_status status;

            fixed (byte* pName = name)
            {
                status = NApi.CreateFunction(env, pName, (nuint)name.Length, callback, 0, out nint fn);
                if (status == napi_status.napi_ok)
                {
                    NApi.SetNamedProperty(env, exports, pName, fn);
                }
                return status;
            }
        }

        private static nint ResolveDllImport(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
        {
            if (libraryName is not "node")
            {
                throw new Exception("AstroDll.ResolveDllImport(...): the libraryName parameter is not 'node'.");
            }
            return NativeLibrary.GetMainProgramHandle();
        }

        #endregion

        #region Error Handling

        internal static void ThrowErrorBackToNode(nint env, Exception exception)
        {
            ThrowErrorBackToNode(env, exception.ToString());
        }

        internal static void ThrowErrorBackToNode(nint env, string message)
        {
            int byteCount = Encoding.UTF8.GetByteCount(message);
            byte[]? rented = null;
            Span<byte> buf = byteCount < 512
                ? stackalloc byte[byteCount + 1]
                : (rented = ArrayPool<byte>.Shared.Rent(byteCount + 1));

            try
            {
                Encoding.UTF8.GetBytes(message, buf);
                buf[byteCount] = 0; // napi_throw_error requires a null-terminated string
                fixed (byte* p = buf)
                {
                    NApi.ThrowError(env, null, p);
                }
            }
            finally
            {
                if (rented is not null)
                    ArrayPool<byte>.Shared.Return(rented);
            }
        }

        #endregion

    }
}

