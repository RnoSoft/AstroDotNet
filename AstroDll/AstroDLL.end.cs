// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RnoSoft.AstroDLL
{
    public static partial class AstroDLL
    {
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint End(nint env, nint info)
        {
            // Only one thread is executing this code, so it does not need to be thread safe.

            try
            {
                if (_mode == Mode.Build)
                {
                    _buildInfo!.Write("build.end: "u8);
                }
                else
                {
                    _buildInfo!.Write("server.end: "u8);
                }
                _buildInfo.Write(Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("u")));
                _buildInfo.Write(Constants.NewLineUTF8.Span);
                _buildInfo.Flush();
                _buildInfo.Close();

                return 0;
            }
            catch (Exception ex)
            {
                ThrowErrorBackToNode(env, ex);
                return 0;
            }
        }
    }
}
