// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore;
using RnoSoft.AstroCore.Logging;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    public static unsafe partial class AstroDLL
    {
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint BuildInfoWrite(nint env, nint info)
        {
            byte[]? rented = null;

            try
            {
                int pi = -1;
                napi_status status;
                string message;
                nuint argc = (nuint)(1);
                nint* argv = stackalloc nint[1];

                status = NApi.GetCallbackInfo(env, info, &argc, argv, null, null);
                if (status != napi_status.napi_ok)
                {
                    message = "AstroDll BuildInfoWrite(..): unexpected napi_status calling 'NApi.GetCallbackInfo'";
                    goto NapiParameterError;
                }
                if ((int)argc != 1)
                {
                    message = "AstroDll BuildInfoWrite(..): expecting one argument, the message to write";
                    goto NapiParameterError;
                }

                status = NApi.GetValueStringUtf8(env, argv[0], null, 0, out nuint m);
                if (status != napi_status.napi_ok)
                {
                    pi = 1;
                    message = "AstroDll BuildInfoWrite(..): unexpected napi_status status getting the length of a parameter";
                    goto NapiParameterError;
                }

                int i = (int)m;
                int j = i + 1;
                m++;
                Span<byte> buf = m <= 512 ? stackalloc byte[j] : (rented = ArrayPool<byte>.Shared.Rent(j));

                fixed (byte* p = buf)
                {
                    status = NApi.GetValueStringUtf8(env, argv[0], p, m, out _);
                    if (status != napi_status.napi_ok)
                    {
                        pi = 1;
                        message = "AstroDll BuildInfoWrite(..): unexpected napi_status status getting the message to write";
                        goto NapiParameterError;
                    }
                }

                lock (_s_lock)
                {
                    // This must be thread safe.
                    _buildInfo!.Write(buf[..i]);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Flush();
                }

                return 0;

            NapiParameterError:
                ThrowErrorBackToNode(env, $"{message}; napi_status = {status}; parameter_index = {pi}.");
                return 0;
            }

            catch (Exception ex)
            {
                DateTime dt = Logger.LogException(ex);
                string s = dt.ToString("dd/MMM/yyyy HH:mm:ss.fffffff");
                string m = $"AstroDLL BuildInfoWrite(), unexpected exception @ {s}{Constants.NewLineUTF8}{ex.Message}";
                ThrowErrorBackToNode(env, ex.Message);
                return 0;
            }

            finally
            {
                if (rented is not null)
                {
                    ArrayPool<byte>.Shared.Return(rented);
                }
            }
        }
    }
}
