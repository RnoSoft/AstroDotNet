// This file is licensed under the MIT license.
// --------------------------------------------

using System.Buffers;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.Text.Unicode;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    public static unsafe partial class AstroDll
    {
        /// <summary>
        /// greet(name: string): string — Returns a greeting message.
        /// </summary>
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint WriteToLog(nint env, nint info)
        {
            // The message is not converted to a string, because it will need to be converted
            // back to Ruf8 for writing to the file. Just leave it as Utf8, hopefully on the
            // stack. 

            try
            {
                nuint argc = (nuint)(1);
                nint* argv = stackalloc nint[1];
                NApi.GetCallbackInfo(env, info, &argc, argv, null, null);

                if ((int)argc <= 0)
                    return 0;

                // First call gets the UTF-8 byte length
                NApi.GetValueStringUtf8(env, argv[0], null, 0, out nuint len);

                // Allocate a buffer — on the stack for small strings, from the pool for large ones
                int bufLen = (int)len + 1;
                byte[]? rented = null;
                Span<byte> buf = bufLen <= 512
                    ? stackalloc byte[bufLen]
                    : (rented = ArrayPool<byte>.Shared.Rent(bufLen));

                try
                {
                    fixed (byte* p = buf)
                        NApi.GetValueStringUtf8(env, argv[0], p, len + 1, out _);
                }
                finally
                {
                    if (rented is not null)
                        ArrayPool<byte>.Shared.Return(rented);
                }

                lock (_lock)
                {
                    _logFile!.Write(buf);
                    _logFile.Write(_newLine);
                    _logFile.Flush();
                }

                return 0;
            }

            catch (Exception ex)
            {
                ThrowErrorBackToNode(env, ex.Message);
                return 0;
            }
        }
    }
}
