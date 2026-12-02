// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore;
using RnoSoft.AstroCore.Logging;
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
        #region Initialisation

        [UnmanagedCallersOnly(EntryPoint = "napi_register_module_v1", CallConvs = [typeof(CallConvCdecl)])]
        public static nint Init(nint env, nint exports)
        {
            try
            {
                napi_status status;
                ReadOnlySpan<byte> name;

                NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), ResolveDLLImport);
                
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
                string message = $"AstroDll.RegisterFunction(...): register function failed; name = '{Constants.UTF8Encoding.GetString(name)}'; napi_status: {status}.";
                ThrowErrorBackToNode(env, message);
                return exports;
            }

            catch (Exception ex)
            {
                DateTime dt = Logger.LogException(ex);
                string s = dt.ToString("dd/MMM/yyyy HH:mm:ss.fffffff");
                string m = $"AstroDLL Start(), unexpected exception @ {s}{Constants.NewLineUTF8}{ex.Message}";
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

        private static nint ResolveDLLImport(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
        {
            if (libraryName is not "node")
            {
                throw new Exception("AstroDll.ResolveDLLImport(...): the 'libraryName' parameter is not 'node'.");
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

        #region Parameters

        private static napi_status GetParameterInfoBufferContainsOneParam(int paramCount, nint env, nint info, nint* argv, Span<nuint> paramLengths, out nuint bufLength)
        {
            nuint argc = (nuint)paramCount;

            bufLength = 0;
            napi_status status = NApi.GetCallbackInfo(env, info, &argc, argv, null, null);
            if (status != napi_status.napi_ok)
            {
                return status;
            }
            if ((int)argc != paramCount)
            {
                throw new Exception("The number of parameters is not as expected.");
            }

            bufLength = 0;
            for (int i = 0; i < paramCount; i++)
            {
                status = NApi.GetValueStringUtf8(env, argv[i], null, 0, out nuint len);
                if (status != napi_status.napi_ok)
                {
                    return status;
                }
                len++;  // includes trailing zero.
                paramLengths[i] = len;
                if (len > bufLength)
                {
                    bufLength = len;
                }
            }

            return napi_status.napi_ok;
        }

        private static napi_status GetParameterInfoBufferContainsMany(int paramCount, nint env, nint info, nint* argv, Span<nuint> paramLengths, out nuint bufLength)
        {
            nuint argc = (nuint)paramCount;

            bufLength = 0;
            napi_status status = NApi.GetCallbackInfo(env, info, &argc, argv, null, null);
            if (status != napi_status.napi_ok)
            {
                return status;
            }
            if ((int)argc != paramCount)
            {
                throw new Exception("The number of parameters is not as expected.");
            }

            bufLength = 0;
            for (int i = 0; i < paramCount; i++)
            {
                status = NApi.GetValueStringUtf8(env, argv[i], null, 0, out nuint len);
                if (status != napi_status.napi_ok)
                {
                    return status;
                }
                len++;  // includes trailing zero.
                paramLengths[i] = len;
                bufLength += len;
            }

            return napi_status.napi_ok;
        }

        #endregion
    }
}

