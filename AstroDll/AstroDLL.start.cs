// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore;
using RnoSoft.AstroCore.Links;
using RnoSoft.AstroCore.Logging;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    public static unsafe partial class AstroDLL
    {
        private readonly static Lock _s_lock = new();

        private static Mode _mode = Mode.Unknown;
        private static string _directoryWebsiteDatabase = "";
        private static string _directoryLogs = "";
        private static string _site = "";
        private static Links _linksExternal = Links.NullLinksExternal;
        private static Links _linksInternal = Links.NullLinksInternal;
        private static FileStream? _buildInfo = null;



        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint Start(nint env, nint info)
        {
            byte[]? rented = null;

            try
            {
                int pi = -1;
                napi_status status;
                int paramCount = 4;
                nint* argv = stackalloc nint[paramCount];
                Span<nuint> paramLengths = stackalloc nuint[paramCount];
                string message;

                status = GetParameterInfoBufferContainsOneParam(paramCount, env, info, argv, paramLengths, out nuint bufLength);
                if (status != napi_status.napi_ok)
                {
                    message = "AstroDll Start(..): unexpected napi_status calling 'GetParameterInfoBufferContainsOneParam(...)'";
                    goto NapiParameterError;
                }

                int l = (int)bufLength;
                Span<byte> buf = bufLength <= 512 ? stackalloc byte[l] : (rented = ArrayPool<byte>.Shared.Rent(l));

                nuint m = paramLengths[0];
                fixed (byte* p = buf)
                {
                    status = NApi.GetValueStringUtf8(env, argv[0], p, m, out _);
                    if (status != napi_status.napi_ok)
                    {
                        message = "AstroDll Start(..): unexpected napi_status status getting the mode";
                        goto NapiParameterError;
                    }
                }
                ReadOnlySpan<byte> val = buf[..((int)m - 1)];
                switch (val.Length)
                {
                    case 5 when MemoryExtensions.SequenceEqual(val, "build"u8):
                        _mode = Mode.Build;
                        break;

                    case 6 when MemoryExtensions.SequenceEqual(val, "server"u8):
                        _mode = Mode.Server;
                        break;

                    default:
                        pi = 1;
                        message = "AstroDll Start(..): the mode should be 'server' or 'build' (case sensetive); value = '" + Constants.UTF8Encoding.GetString(val) + "'";
                        goto NapiParameterError;
                }

                m = paramLengths[1];
                fixed (byte* p = buf)
                {
                    status = NApi.GetValueStringUtf8(env, argv[1], p, m, out _);
                }
                if (status != napi_status.napi_ok)
                {
                    pi = 2;
                    message = "AstroDll Start(..): unexpected napi_status status getting the website database directory";
                    goto NapiParameterError;
                }
                _directoryWebsiteDatabase = Constants.UTF8Encoding.GetString(buf[..((int)m - 1)]);
                if (!Directory.Exists(_directoryWebsiteDatabase))
                {
                    pi = 2;
                    message = "AstroDll Start(..): the website database directory does not exist; directory = '" + _directoryWebsiteDatabase + "'";
                    goto NapiParameterError;
                }

                m = paramLengths[2];
                fixed (byte* p = buf)
                {
                    status = NApi.GetValueStringUtf8(env, argv[2], p, m, out _);
                }
                if (status != napi_status.napi_ok)
                {
                    pi = 3;
                    message = "AstroDll Start(..): unexpected napi_status status getting the log directory";
                    goto NapiParameterError;
                }
                _directoryLogs = Constants.UTF8Encoding.GetString(buf[..((int)m - 1)]);
                if (!Directory.Exists(_directoryLogs))
                {
                    Directory.CreateDirectory(_directoryLogs);
                }
                Logger.LogDirectory = _directoryLogs;

                m = paramLengths[3];
                fixed (byte* p = buf)
                {
                    status = NApi.GetValueStringUtf8(env, argv[3], p, m, out _);
                }
                if (status != napi_status.napi_ok)
                {
                    pi = 4;
                    message = "AstroDll Start(..): unexpected napi_status status getting the site";
                    goto NapiParameterError;
                }
                _site = Constants.UTF8Encoding.GetString(buf[..((int)m - 1)]);

                LoadLinkResult result = Links.LoadLinks(LinkType.External, _directoryWebsiteDatabase, _site, out _linksExternal);
                if (result != LoadLinkResult.OK)
                {
                    message = Links.GetLoadLinksResultMessage(result);
                    goto NapiParameterError;
                }

                result = Links.LoadLinks(LinkType.Internal, _directoryWebsiteDatabase, _site, out _linksInternal);
                if (result != LoadLinkResult.OK)
                {
                    message = Links.GetLoadLinksResultMessage(result);
                    goto NapiParameterError;
                }




                if (_mode == Mode.Build)
                {
                    _buildInfo = new FileStream(Path.Join(_directoryWebsiteDatabase, "BuildInfo.txt"), FileMode.Create, FileAccess.Write, FileShare.Read);
                    _buildInfo.Write("build.start: "u8);
                }
                else
                {
                    _buildInfo = new FileStream(Path.Join(_directoryLogs, "ServerInfo.txt"), FileMode.Create, FileAccess.Write, FileShare.Read);
                    _buildInfo.Write("server.start: "u8);
                }
                _buildInfo.Write(Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("u")));
                _buildInfo.Write(Constants.NewLineUTF8.Span);
                _buildInfo.Write("directory.website.database: "u8);
                _buildInfo.Write(Constants.UTF8Encoding.GetBytes(_directoryWebsiteDatabase));
                _buildInfo.Write(Constants.NewLineUTF8.Span);
                _buildInfo.Write("directory.log: "u8);
                _buildInfo.Write(Constants.UTF8Encoding.GetBytes(_directoryLogs));
                _buildInfo.Write(Constants.NewLineUTF8.Span);
                _buildInfo.Write("site: "u8);
                _buildInfo.Write(Constants.UTF8Encoding.GetBytes(_site));
                _buildInfo.Write(Constants.NewLineUTF8.Span);
                _buildInfo.Flush();

                return 0;

            NapiParameterError:
                ThrowErrorBackToNode(env, $"{message}; napi_status = {status}; parameter_index = {pi}.");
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
