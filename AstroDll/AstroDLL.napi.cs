// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Buffers;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    public static unsafe partial class AstroDll
    {
        // All methods that can be called from node.js must be thread safe, unless otherwise specified. 
        //
        // All methods that can be called from node.js must be fast, no long running code.
        //
        // This code uses goto's of you don't like the goto, tough. Sometimes they make things easier, and
        // more efficient.

        private readonly static UTF8Encoding _utf8Encoding = new(false, true);
        private readonly static byte[] _newLine = _utf8Encoding.GetBytes(Environment.NewLine);
        private readonly static Lock _lock = new();

        private static State _state = State.NotInUse;
        private static Mode _mode = Mode.Unknown;
        private static string _websiteDatabaseDirectory = "";
        private static string _logDirectory = "";
        private static FileStream? _logFile = null;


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

                name = "writeToLog"u8;
                RegisterFunction(env, exports, name, &WriteToLog);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                return exports;

            RegisterFunctionFailed:
                string message = $"AstroDll.RegisterFunction(...): register function failed; name = '{_utf8Encoding.GetString(name)}'; napi_status: '{status}'.";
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





        #region Marshalling helpers

        /// <summary>
        /// Reads a JavaScript string argument at the given index from a callback's arguments.
        /// Returns null if the argument is missing.
        /// </summary>
        private static string? GetStringArg(nint env, nint info, int index)
        {
            nuint argc = (nuint)(index + 1);
            nint* argv = stackalloc nint[index + 1];
            NApi.GetCallbackInfo(env, info, &argc, argv, null, null);

            if ((int)argc <= index)
                return null;

            // First call gets the UTF-8 byte length
            NApi.GetValueStringUtf8(env, argv[index], null, 0, out nuint len);

            // Allocate a buffer — on the stack for small strings, from the pool for large ones
            int bufLen = (int)len + 1;
            byte[]? rented = null;
            Span<byte> buf = bufLen <= 512
                ? stackalloc byte[bufLen]
                : (rented = ArrayPool<byte>.Shared.Rent(bufLen));

            try
            {
                fixed (byte* p = buf)
                    NApi.GetValueStringUtf8(env, argv[index], p, len + 1, out _);

                return Encoding.UTF8.GetString(buf[..(int)len]);
            }
            finally
            {
                if (rented is not null)
                    ArrayPool<byte>.Shared.Return(rented);
            }
        }

        /// <summary>
        /// Creates a JavaScript string value from a .NET string.
        /// </summary>
        private static nint CreateJsString(nint env, string value)
        {
            int byteCount = Encoding.UTF8.GetByteCount(value);

            byte[]? rented = null;
            Span<byte> buf = byteCount <= 512
                ? stackalloc byte[byteCount]
                : (rented = ArrayPool<byte>.Shared.Rent(byteCount));

            try
            {
                Encoding.UTF8.GetBytes(value, buf);
                nint result;
                fixed (byte* p = buf)
                    NApi.CreateStringUtf8(env, p, (nuint)byteCount, out result);
                return result;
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

