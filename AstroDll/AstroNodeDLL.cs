// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore;
using RnoSoft.AstroCore.Links;
using RnoSoft.AstroCore.Logging;
using System.Buffers;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    public enum Mode { Unknown = 0, Server, Build }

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
                ThrowErrorBackToNode(env, ex);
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

        // We don't expect errors to happen very often, so this code is not incredibly efficient,
        // and always allocates in managed memory rather than the stack. Stack allocations are not
        // used because we do not know how much stack allocations were done in calling methods.
        // Code in this class does a lot of stack allocating.

        internal static void ThrowErrorBackToNode(nint env, Exception exception)
        {
            DateTime dt = Logger.LogException(exception);
            string s = dt.ToString("dd/MMM/yyyy HH:mm:ss.fffffff");
            string m = $"AstroDLL Start(), unexpected exception @ {s}{Environment.NewLine}{exception.Message}";
            ThrowErrorBackToNode(env, m);
        }

        internal static void ThrowErrorBackToNode(nint env, string message)
        {
            byte[]? rented = null;
            int maxByteCount = Constants.UTF8Encoding.GetByteCount(message);
            maxByteCount++;

            try
            {
                rented = ArrayPool<byte>.Shared.Rent(maxByteCount);
                int len = Encoding.UTF8.GetBytes(message, rented);
                rented[len] = 0; // napi_throw_error requires a null-terminated string
                fixed (byte* p = rented)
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

        #region Parameters, Incoming

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static napi_status GetParameterInfoBufferContainsOneParam(int paramCount, nint env, nint info, nint* argv, Span<nuint> paramLengths, out nuint bufLength)
        {
            // After a lot of thought I decided to aggressivly inline this method to make the Node methods 
            // as efficient as possible. Hopefully they can now make better use of available registers.
            // Remember, this code is compiled ahead of time (AOPT).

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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static napi_status GetParameterInfoBufferContainsManyParam(int paramCount, nint env, nint info, nint* argv, Span<nuint> paramLengths, out nuint bufLength)
        {
            // After a lot of thought I decided to aggressivly inline this method to make the Node methods 
            // as efficient as possible. Hopefully they can now make better use of available registers.
            // Remember, this code is compiled ahead of time (AOPT).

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

        private static readonly SearchValues<byte> _s_ControlCharacters = SearchValues.Create(
                        "\u0000\u0001\u0002\u0003\u0004\u0005\u0006\u0007\u0008\u0009\u000A\u000B\u000C\u000D\u000E\u000F\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F"u8);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ReadOnlySpan<byte> CheckControlCharsAndTrim(ReadOnlySpan<byte> buff)
        {
            // After a lot of thought I decided to aggressivly inline this method to make the Node methods 
            // as efficient as possible. Hopefully they can now make better use of available registers.
            // Remember, this code is compiled ahead of time (AOT).
            //
            // Returns a zero length span if buff contains control characters or the value is all spaces.
            int ind = MemoryExtensions.IndexOfAny(buff, _s_ControlCharacters);
            if (ind >= 0)
            {
                return default;
            }
            return MemoryExtensions.Trim(buff, (byte)' ');
        }

        #endregion

        #region Start

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint Start(nint env, nint info)
        {
            // We expect four input parameters:
            //
            //      Mode                            Should be 'build' or 'server', case sensitive.
            //      Website Database Directory      The directory must exist.
            //      Log directory                   The directory does not need to exist, it will be createed.
            //      Site                            For example: retirednotout.uk. or astro.retirednotout.uk.
            //
            // Most of the time the parameters buffer will be on the stack, the total length of the parameters
            // should be less than 512 bytes (remeber they are utf8).
            // Parameter values mustn't contain control characters, they are stripped of leading and trailing
            // spaces, the value must not be all space.
            // Strings that come from node always have a trailing binary zero, this needs to be removed so it
            // does not appear in a .net string.

            byte[]? rented = null;

            try
            {
                int pi = -1;
                napi_status status;
                int paramCount = 4;
                nint* argv = stackalloc nint[paramCount];
                Span<nuint> paramLengths = stackalloc nuint[paramCount];
                string message;

                status = GetParameterInfoBufferContainsManyParam(paramCount, env, info, argv, paramLengths, out nuint bufLength);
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
                l = (int)m - 1;
                ReadOnlySpan<byte> mode = buf[..l];
                buf = buf[l..];
                switch (mode.Length)
                {
                    case 5 when MemoryExtensions.SequenceEqual(mode, "build"u8):
                        _mode = Mode.Build;
                        break;
                    case 6 when MemoryExtensions.SequenceEqual(mode, "server"u8):
                        _mode = Mode.Server;
                        break;
                    default:
                        pi = 1;
                        message = "AstroDll Start(..): the mode should be 'server' or 'build' (case sensetive).";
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
                l = (int)m - 1;
                ReadOnlySpan<byte> wdd = CheckControlCharsAndTrim(buf[..l]);
                buf = buf[l..];
                if (wdd.Length == 0)
                {
                    message = "AstroDll Start(..): the website database directory is invalid (no control chars, not all space).";
                }
                _directoryWebsiteDatabase = Constants.UTF8Encoding.GetString(wdd);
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
                l = (int)m - 1;
                ReadOnlySpan<byte> ld = CheckControlCharsAndTrim(buf[..l]);
                buf = buf[l..];
                if (ld.Length == 0)
                {
                    message = "AstroDll Start(..): the log directory is invalid (no control chars, not all space).";
                }
                _directoryLogs = Constants.UTF8Encoding.GetString(ld);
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
                l = (int)m - 1;
                ReadOnlySpan<byte> site = CheckControlCharsAndTrim(buf[..l]);
                buf = buf[l..];
                if (site.Length == 0)
                {
                    message = "AstroDll Start(..): the site is invalid (no control chars, not all space)";
                }
                _site = Constants.UTF8Encoding.GetString(site);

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
                    // We only write buld information if we are in build mode.
                    // Some managed strings are created here, can live with this, this method is only called once for a build.
                    string d = Path.Join(_directoryWebsiteDatabase, "BuildInfo", _site);
                    if (!Directory.Exists(d))
                    {
                        Directory.CreateDirectory(d);
                    }
                    string f = Path.Join(d, "buildinfo.txt");
                    _buildInfo = new FileStream(f, FileMode.Create, FileAccess.Write, FileShare.Read, 8192);
                    _buildInfo.Write("build.start: "u8);
                    _buildInfo.Write(Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("u")));
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Write("directory.website.database: "u8);
                    _buildInfo.Write(wdd);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Write("directory.log: "u8);
                    _buildInfo.Write(ld);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Write("site: "u8);
                    _buildInfo.Write(site);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                }

                return 0;

            NapiParameterError:
                ThrowErrorBackToNode(env, $"{message}; napi_status = {status}; parameter_index = {pi}.");
                return 0;
            }

            catch (Exception ex)
            {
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

        #endregion

        #region End

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint End(nint env, nint info)
        {
            try
            {
                // We only write buld information if we are in build mode.
                if (_mode == Mode.Build)
                {
                    _buildInfo!.Write("build.end: "u8);
                    _buildInfo.Write(Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("u")));
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Flush();
                    _buildInfo.Close();
                    _buildInfo = null;
                    return 0;
                }

                _mode = Mode.Unknown;
                _directoryLogs = "";
                _directoryWebsiteDatabase = "";
                _site = "";
                _linksExternal = Links.NullLinksExternal;
                _linksInternal = Links.NullLinksInternal;

                return 0;
            }

            catch (Exception ex)
            {
                ThrowErrorBackToNode(env, ex);
                return 0;
            }
        }

        #endregion

        #region BuildInfo

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint BuildInfoWrite(nint env, nint info)
        {
            byte[]? rented = null;

            try
            {
                // We only write buld information if we are in build mode. Pointless continuing if
                // we are not in build mode.

                if (_mode != Mode.Build)
                {
                    return 0;
                }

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
                }

                return 0;

            NapiParameterError:
                ThrowErrorBackToNode(env, $"{message}; napi_status = {status}; parameter_index = {pi}.");
                return 0;
            }

            catch (Exception ex)
            {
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

        #endregion

        #region  GetExternalLink and GetInternalLink

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint GetExternalLink(nint env, nint info)
        {
            return GetLink(env, info, LinkType.External, _linksExternal);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint GetInternalLink(nint env, nint info)
        {
            return GetLink(env, info, LinkType.Internal, _linksInternal);
        }

        private static nint GetLink(nint env, nint info, LinkType type, Links links)
        {
            byte[]? rented = null;

            try
            {
                napi_status status;
                int paramCount = 2;
                nint* argv = stackalloc nint[paramCount];
                Span<nuint> paramLengths = stackalloc nuint[paramCount];
                string message;

                status = GetParameterInfoBufferContainsManyParam(paramCount, env, info, argv, paramLengths, out nuint bufLength);
                if (status != napi_status.napi_ok)
                {
                    message = "AstroDll Start(..): unexpected napi_status calling 'GetParameterInfoBufferContainsOneParam(...)'";
                    goto NapiParameterError;
                }
                int l = (int)bufLength;
                Span<byte> buf = bufLength <= 512 ? stackalloc byte[l] : (rented = ArrayPool<byte>.Shared.Rent(l));

                nuint m = paramLengths[0];
                int i = (int)m;
                Span<byte> name = buf[0..i];
                buf = buf[i..];
                fixed (byte* p = name)
                {
                    status = NApi.GetValueStringUtf8(env, argv[0], p, m, out _);
                    if (status != napi_status.napi_ok)
                    {
                        message = "AstroDll GetLink(..): unexpected napi_status status getting the link name";
                        goto NapiParameterError;
                    }
                }
                name = name[0..(i - 1)];

                m = paramLengths[1];
                i = (int)m;
                Span<byte> slug = buf[0..i];
                buf = buf[i..];
                fixed (byte* p = slug)
                {
                    status = NApi.GetValueStringUtf8(env, argv[1], p, m, out _);
                    if (status != napi_status.napi_ok)
                    {
                        message = "AstroDll GetLink(..): unexpected napi_status status getting the slug";
                        goto NapiParameterError;
                    }
                }
                slug = slug[0..(i - 1)];

                ReadOnlySpan<byte> link = links.GetLink(name);

                if (_mode == Mode.Build)
                {
                    // We only write buld information if we are in build mode.
                    lock (_s_lock)
                    {
                        if (type == LinkType.External)
                        {
                            _buildInfo!.Write("link.external:"u8);
                        }
                        else
                        {
                            _buildInfo!.Write("link.internal:"u8);
                        }
                        _buildInfo!.Write(name);
                        _buildInfo.WriteByte((byte)',');
                        _buildInfo.Write(slug);
                        _buildInfo.Write(Constants.NewLineUTF8.Span);
                    }
                }

                fixed (byte* p = link)
                {
                    status = NApi.CreateStringUtf8(env, p, (nuint)link.Length, out nint result);
                    if (status != napi_status.napi_ok)
                    {
                        message = "AstroDll GetLink(..): unexpected napi_status setting the return value";
                        goto NapiParameterError;
                    }
                    return result;
                }


            NapiParameterError:
                ThrowErrorBackToNode(env, $"{message}; link type = {type}; napi_status = {status}.");
                return 0;
            }

            catch (Exception ex)
            {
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


        #endregion
    }
}

