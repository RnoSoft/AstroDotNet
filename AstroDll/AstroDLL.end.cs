// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore;
using RnoSoft.AstroCore.Links;
using RnoSoft.AstroCore.Logging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RnoSoft.AstroDLL
{
    public static partial class AstroDLL
    {
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint End(nint env, nint info)
        {
            try
            {
                _mode = Mode.Unknown;
                _directoryLogs = "";
                _directoryWebsiteDatabase = "";
                _site = "";
                _linksExternal = Links.NullLinksExternal;
                _linksInternal = Links.NullLinksInternal;   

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
                _buildInfo = null;
                return 0;
            }
            catch (Exception ex)
            {
                DateTime dt = Logger.LogException(ex);
                string s = dt.ToString("dd/MMM/yyyy HH:mm:ss.fffffff");
                string m = $"AstroDLL Start(), unexpected exception @ {s}{Constants.NewLineUTF8}{ex.Message}";
                ThrowErrorBackToNode(env, ex);
                return 0;
            }
        }
    }
}
