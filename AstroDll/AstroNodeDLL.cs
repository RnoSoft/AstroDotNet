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

    public static partial class AstroDLL
    {
        // -------------------------------------------------------------------------------------------
        // All .net methods that can be called from node are (and must be) in this class. They are
        // called node methods. The two most important methods are start and end:
        //
        // Start    Called whenever an Astro build or server starts. It's an Astro integration method.
        //          The call is setup in the 'astro.config.mjs' file. A call to this method is made
        //          whenever Astro starts. The call is only made once.
        //
        //      Once start has been successully called, the following methods can be called from
        //      components and layouts during the development of a website or during it's build. 
        //
        //      BuildInfoWrite      Writes data to the build information file.
        //      GetExternalLink     Gets and logs (to build info) the use of an external link.
        //      GetInternalLink     Gets and logs (to build info) the use of an internal link.
        //
        //      These methods are created in the the 'astro.config.mjs' file. They are exported for
        //      use by the website's components and layouts.
        //                      
        //  End     Called whenever an Astro build or server ends. It's an Astro integration method.
        //          The call is setup in the 'astro.config.mjs' file. A call to this method is made
        //          whenever Astro terminates. The call is only made once.
        //
        //      Once end has been called node methods are no longer available until start is
        //      called again. 
        //  
        // Apart from a few exceptions, such as unexpected error handing, code must be as efficient as
        // possible. Except start and end all methods must be threadsafe. Memory allocations must be
        // kept to a minimum.
        //
        // There is only one thread lock, all methods use it. Node is single threaded so we do not
        // have individual method thread locks. It is highly unlikely that node will call more than
        // one node method at a time. Keep code within a lock to a minimum.
        // -------------------------------------------------------------------------------------------
        // String Parameters:
        //
        // Node and .Net internally store strings as UTF16. When a string is passed from Node to .Net
        // it is converted to UTF8 for transmission. If .Net needs an actual string, the UTF8 value
        // needs to be converted back to UTF16, to a string variable. An overhead. The conversion has
        // to happen on Node. It does not need to happen in .Net.
        //
        // With clever programming we can use the string as UTF8, even if it needs to be a dictionary
        // key (see the Links class is AstroCore). This is the approach taken with this code.
        // 
        // Most of the time, the UTF8 strings passed to a method can be stored on the stack. When a 
        // method is called, 512 bytes of stack is available for this. All string parameters must fit 
        // into this stack allocated array.
        //
        // For transmission a binary zero is added to the end of a UTF8 string, this is ignored.
        // -------------------------------------------------------------------------------------------
        // Number Parameters:
        // 
        // Node stores all numbers as floating point. Most numbers in an Astro website are integers
        // (Int32). When a number is passed to a node method, it is immediatly converted to its
        // actual .Net type. It's inefficient to convert from floating point to integer every time
        // we use the number.
        // -------------------------------------------------------------------------------------------
        // Microsoft.JavaScript.NodeApi:
        //
        // This package contains all of the code needed to get and set properties and initialise the
        // DLL. The file 'NApi.cs' contains method definitions for the various Node API methods. All
        // methods return a napi-status enumerator value. If the value is napi-ok we assume the call
        // was successful otherwise we assume the call failed. If a call failed an error is logged,
        // including the napi-status value and we throw simpler error back to Node. More error data
        // might be available, for now we just ignore it.
        //
        // Node Api methods are only used in this class, to make it easier to make changes. Especially
        // if we need to report more of the NApi error info. At present (December 2026) there is no
        // .Net 11 version.
        //
        // The Node Api documentation is here: https://nodejs.org/api/n-api.html.
        //
        // These methods require pointers to varuabkles, which means unsafe code. In future releases
        // of .Net (12) unsafe will change. For this reason keep unsafe regions to an absolute minimum.
        //
        // https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/proposals/unsafe-evolution
        // -------------------------------------------------------------------------------------------
        // Unhandled Exceptions:
        //
        // These are logged to a file before the method returns. This approach allows detailed error
        // info to be logged from .Net and a smaller message passed back to Node.
        //
        // In the future, processing a method call might continue after the export method returns. In
        // this case, it's impossible to return the error details to node. See notes for the BuildInfo
        // class.
        //
        // The 'Logger' class in the 'AstroCore' project is used for logging errors.
        // -------------------------------------------------------------------------------------------
        // The code in this solution has not been fully tested yet.
        // -------------------------------------------------------------------------------------------

        private readonly static Lock _s_lock = new();
        private static Mode _mode = Mode.Unknown;
        private static string _directoryWebsiteDatabase = "";
        private static string _directoryLogs = "";
        private static string _site = "";
        private static Links _linksExternal = Links.NullLinksExternal;
        private static Links _linksInternal = Links.NullLinksInternal;
        private static FileStream? _buildInfo = null;

        #region Node Method: Start

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint Start(nint env, nint info)
        {
            // ------------------------------------------------------------------------------------------------
            // We expect four input parameters (in order specified):
            //
            //      Mode                            Should be 'build' or 'server', case sensitive.
            //      Website Database Directory      The directory must exist.
            //      Log Directory                   The directory does not need to exist.
            //      Site                            For example: retirednotout.uk. or astro.retirednotout.uk.
            //
            // When this method is called, error logging is not available until the loggers CreateLogDirectory
            // method is succesfully called. 
            // ------------------------------------------------------------------------------------------------

            const int ParamCount = 4;
            byte[]? rented = null;

            try
            {
                string message;
                Span<nint> parameterInfo = stackalloc nint[ParamCount];

                if (!GetParameterInfo(env, info, "Start", ParamCount, parameterInfo))
                {
                    return 0;
                }

                if (!GetTotalStringParamLength(env, "Start", out int totalLen, parameterInfo[0], parameterInfo[1], parameterInfo[2], parameterInfo[3]))
                {
                    return 0;
                }

                Span<byte> buf = totalLen <= 512 ? stackalloc byte[totalLen] : (rented = ArrayPool<byte>.Shared.Rent(totalLen));

                // Create the log directory first so that we are able to log unhandled exceptions.
                if (!GetParamAsUTF8(env, parameterInfo[2], "Start(DirectoryLogs)", buf, out int used))
                {
                    return 0;
                }
                ReadOnlySpan<byte> drl = buf[0..used];
                buf = buf[used..];
                _directoryLogs = Constants.UTF8Encoding.GetString(drl);
                message = Logger.CreateLogDirectory(DateTime.Now, _directoryLogs);
                if (message.Length > 0)
                {
                    goto NapiMessage;
                }

                if (!GetParamAsUTF8(env, parameterInfo[0], "Start(Mode)", buf, out used))
                {
                    return 0;
                }
                ReadOnlySpan<byte> mde = buf[0..used];
                buf = buf[used..];
                switch (mde.Length)
                {
                    case 5 when MemoryExtensions.SequenceEqual(mde, "build"u8):
                        _mode = Mode.Build;
                        break;
                    case 6 when MemoryExtensions.SequenceEqual(mde, "server"u8):
                        _mode = Mode.Server;
                        break;
                    default:
                        message = "The 'Start(Mode)' parameter value must be 'server' or 'build' (case sensitive).";
                        goto NapiMessage;
                }

                if (!GetParamAsUTF8(env, parameterInfo[1], "Start(DirectoryWebsiteDatabase)", buf, out used))
                {
                    return 0;
                }
                ReadOnlySpan<byte> drd = buf[0..used];
                buf = buf[used..];
                _directoryWebsiteDatabase = Constants.UTF8Encoding.GetString(drd);

                if (!GetParamAsUTF8(env, parameterInfo[3], "Start(Site)", buf, out used))
                {
                    return 0;
                }
                ReadOnlySpan<byte> ste = buf[0..used];
                _site = Constants.UTF8Encoding.GetString(ste);

                LoadLinkResult result = Links.LoadLinks(LinkType.External, _directoryWebsiteDatabase, _site, out _linksExternal);
                if (result != LoadLinkResult.OK)
                {
                    message = Links.GetLoadLinksResultMessage(result);
                    goto NapiMessage;
                }

                result = Links.LoadLinks(LinkType.Internal, _directoryWebsiteDatabase, _site, out _linksInternal);
                if (result != LoadLinkResult.OK)
                {
                    message = Links.GetLoadLinksResultMessage(result);
                    goto NapiMessage;
                }

                if (_mode == Mode.Build)
                {
                    // We only write build information if we are in build mode.
                    string d = Path.Join(_directoryWebsiteDatabase, "BuildInfo", _site);
                    if (!Directory.Exists(d))
                    {
                        Directory.CreateDirectory(d);
                    }
                    _buildInfo = new FileStream(Path.Join(d, "buildinfo.txt"), FileMode.Create, FileAccess.Write, FileShare.Read, 8192);
                    _buildInfo.Write("build.start: "u8);
                    _buildInfo.Write(Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss.fffffff")));
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Write("mode: "u8);
                    _buildInfo.Write(mde);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Write("dir.website.database: "u8);
                    _buildInfo.Write(drd);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Write("dir.logs: "u8);
                    _buildInfo.Write(drl);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Write("site: "u8);
                    _buildInfo.Write(ste);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                }

                return 0;
                // DO NOT CONTINUE UNLESS WE HAVE AN ERROR.

            NapiMessage:
                ThrowErrorBackToNode(env, message);
            }

            catch (Exception exc)
            {
                ThrowExceptionBackToNode(env, exc, "Start");
            }

            finally
            {
                if (rented is not null)
                {
                    ArrayPool<byte>.Shared.Return(rented);
                }
            }

            // We only arrive here if there was an error, reset the state.
            _mode = Mode.Unknown;
            _directoryWebsiteDatabase = "";
            _directoryLogs = "";
            _site = "";
            _linksExternal = Links.NullLinksInternal;
            _linksInternal = Links.NullLinksInternal;
            if(_buildInfo is not null)
            {
                _buildInfo.Flush();
                _buildInfo.Dispose();
            }
            return 0;
        }

        #endregion

        #region Node Method: End

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint End(nint env, nint info)
        {
            try
            {
                if (_mode == Mode.Build)
                {
                    // We only write buld information if we are in build mode.
                    _buildInfo!.Write("build.end: "u8);
                    _buildInfo.Write(Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss.fffffff")));
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                    _buildInfo.Flush();
                    _buildInfo.Close();
                    _buildInfo = null;
                }

                _mode = Mode.Unknown;
                _directoryWebsiteDatabase = "";
                _directoryLogs = "";
                _site = "";
                _linksExternal = Links.NullLinksInternal;
                _linksInternal = Links.NullLinksInternal;
                 return 0;
            }

            catch (Exception ex)
            {
                ThrowExceptionBackToNode(env, ex, "End");
                return 0;
            }
        }

        #endregion

        #region Node Method: BuildInfo

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint BuildInfoWrite(nint env, nint info)
        {
            const int ParamCount = 1;
            byte[]? rented = null;

            try
            {
                // We only write build information if we are in build mode. 
                if (_mode != Mode.Build)
                {
                    return 0;
                }

                Span<nint> parameterInfo = stackalloc nint[ParamCount];
                if (!GetParameterInfo(env, info, "BuildInfoWrite", ParamCount, parameterInfo))
                {
                    return 0;
                }

                if (!GetLongestStringParamLength(env, "BuildInfoWrite", out int longestLen, parameterInfo[0]))
                {
                    return 0;
                }

                Span<byte> buf = longestLen <= 512 ? stackalloc byte[longestLen] : (rented = ArrayPool<byte>.Shared.Rent(longestLen));
                if (!GetParamAsUTF8(env, parameterInfo[0], "BuildInfoWrite(Message)", buf, out int used))
                {
                    return 0;
                }

                lock (_s_lock)
                {
                    // This must be thread safe.
                    _buildInfo!.Write(buf[0..used]);
                    _buildInfo.Write(Constants.NewLineUTF8.Span);
                }

                return 0;
            }

            catch (Exception ex)
            {
                ThrowExceptionBackToNode(env, ex, "BuildInfoWrite");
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

        #region Node Method: GetExternalLink 

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint GetExternalLink(nint env, nint info)
        {
            const int ParamCount = 2;
            byte[]? rented = null;

            try
            {
                Span<nint> parameterInfo = stackalloc nint[ParamCount];
                if (!GetParameterInfo(env, info, "GetExternalLink", ParamCount, parameterInfo))
                {
                    return 0;
                }

                if (!GetTotalStringParamLength(env, "GetExternalLink", out int totalLen, parameterInfo[0], parameterInfo[1]))
                {
                    return 0;
                }

                Span<byte> buf = totalLen <= 512 ? stackalloc byte[totalLen] : (rented = ArrayPool<byte>.Shared.Rent(totalLen));

                if (!GetParamAsUTF8(env, parameterInfo[0], "GetExternalLink(Name)", buf, out int bufUsed))
                {
                    return 0;
                }
                ReadOnlySpan<byte> name = buf[0..bufUsed];

                buf = buf[bufUsed..];
                if (!GetParamAsUTF8(env, parameterInfo[1], "GetExternalLink(Slug)", buf, out bufUsed))
                {
                    return 0;
                }
                ReadOnlySpan<byte> slug = buf[0..bufUsed];

                ReadOnlySpan<byte> link = _linksExternal.GetLink(name);
                if (_mode == Mode.Build)
                {
                    // We only write buld information if we are in build mode.
                    lock (_s_lock)
                    {
                        _buildInfo!.Write("link.external:"u8);
                        _buildInfo.Write(name);
                        _buildInfo.WriteByte((byte)',');
                        _buildInfo.Write(slug);
                        _buildInfo.Write(Constants.NewLineUTF8.Span);
                    }
                }

                if (!SetReturnUTF8(env, link, out nint result))
                {
                    return 0;
                }
                return result;
            }

            catch (Exception ex)
            {
                ThrowExceptionBackToNode(env, ex, "GetExternalLink");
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

        #region Node Method: GetInternalLink

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint GetInternalLink(nint env, nint info)
        {
            const int ParamCount = 2;
            byte[]? rented = null;

            try
            {
                Span<nint> parameterInfo = stackalloc nint[ParamCount];
                if (!GetParameterInfo(env, info, "GetInternalLink", ParamCount, parameterInfo))
                {
                    return 0;
                }

                if (!GetTotalStringParamLength(env, "GetInternalLink", out int totalLen, parameterInfo[0], parameterInfo[1]))
                {
                    return 0;
                }

                Span<byte> buf = totalLen <= 512 ? stackalloc byte[totalLen] : (rented = ArrayPool<byte>.Shared.Rent(totalLen));

                if (!GetParamAsUTF8(env, parameterInfo[0], "GetInternalLink(Name)", buf, out int bufUsed))
                {
                    return 0;
                }
                ReadOnlySpan<byte> name = buf[..bufUsed];

                buf = buf[bufUsed..];
                if (!GetParamAsUTF8(env, parameterInfo[1], "GetInternalLink(Slug)", buf, out bufUsed))
                {
                    return 0;
                }
                ReadOnlySpan<byte> slug = buf[..bufUsed];

                ReadOnlySpan<byte> link = _linksInternal.GetLink(name);
                if (_mode == Mode.Build)
                {
                    // We only write buld information if we are in build mode.
                    lock (_s_lock)
                    {
                        _buildInfo!.Write("link.internal:"u8);
                        _buildInfo.Write(name);
                        _buildInfo.WriteByte((byte)',');
                        _buildInfo.Write(slug);
                        _buildInfo.Write(Constants.NewLineUTF8.Span);
                    }
                }

                if (!SetReturnUTF8(env, link, out nint result))
                {
                    return 0;
                }
                return result;
            }

            catch (Exception ex)
            {
                ThrowExceptionBackToNode(env, ex, "GetInternalLink");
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

        #region Method Parameters

        private static bool GetParameterInfo(nint env, nint info, string name, int paramCount, Span<nint> paramInfo)
        {
            string message;
            napi_status status;
            nuint pc = (nuint)paramCount;

            unsafe
            {
                fixed (nint* p = paramInfo)
                {
                    status = NApi.GetCallbackInfo(env, info, &pc, p, null, null);
                }
            }

            if (status != napi_status.napi_ok)
            {
                message = $"Unexpected napi-status getting the parameter information for the '{name}' method: {status}.";
                ThrowErrorBackToNode(env, message);
                return false;
            }

            if ((int)pc != paramCount)
            {
                message = $"The '{name}' method expects {paramCount} parameters.";
                ThrowErrorBackToNode(env, message);
                return false;
            }

            return true;
        }

        private static bool GetLongestStringParamLength(nint env, string name, out int longestParamLength, params ReadOnlySpan<nint> stringParameters)
        {
            nuint pl;
            nuint lpl = 0;
            napi_status status;

            for (int i = 0, l = stringParameters.Length; i < l;  i++)
            {
                unsafe
                {
                    status = NApi.GetValueStringUtf8(env, stringParameters[i], null, 0, out pl);
                }
                if (status != napi_status.napi_ok)
                {
                    string message = $"Unexpected napi-status getting the longest string parameter length: name = {name}; index = '{i}'; status = {status}.";
                    ThrowErrorBackToNode(env, message);
                    longestParamLength = 0;
                    return false;
                }

                if (pl > lpl)
                {
                    lpl = pl;
                }
            }

            // need to allow for binary zero at end of string.
            longestParamLength = (int)lpl + 1;
            return true;
        }

        private static bool GetTotalStringParamLength(nint env, string name, out int longestParamLength, params ReadOnlySpan<nint> stringParameters)
        {
            nuint pl;
            nuint lpl = 0;
            napi_status status;

            for (int i = 0, l = stringParameters.Length; i < l; i++)
            {
                unsafe
                {
                    status = NApi.GetValueStringUtf8(env, stringParameters[i], null, 0, out pl);
                }
                if (status != napi_status.napi_ok)
                {
                    string message = $"Unexpected napi-status getting the total string parameter length: name = {name}; index = '{i}'; status = {status}.";
                    ThrowErrorBackToNode(env, message);
                    longestParamLength = 0;
                    return false;
                }

                lpl += pl;
            }

            // need to allow for binary zero at end of string.
            longestParamLength = (int)lpl + 1;
            return true;
        }

        // -----------------------------------------------------------------------

        private static bool GetParamAsUTF8(nint env, nint argv, string param, Span<byte> buffer, out int bufferUsed)
        {
            nuint pl;
            int bufferLen = buffer.Length;
            int stringLen;
            napi_status status;
            string message;

            bufferUsed = 0;

            // We need to get the length of the parameter's value. The first NApi call returns the
            // value's length without the trailing zero. When we retrieve the actual value there is
            // always a trailing zero. If buffer cannot contain the value and a trailing zero, the
            // value is truncated and no error is returned. Before we get the value we must check
            // there is enough room in the buffer.

            unsafe
            {
                status = NApi.GetValueStringUtf8(env, argv, null, 0, out pl);
            }
            if (status != napi_status.napi_ok)
            {
                message = $"Unexpected napi-status getting the length of the parameter '{param}': {status}.";
                ThrowErrorBackToNode(env, message);
                return false;
            }
            stringLen = (int)pl;
            if (stringLen >= buffer.Length)
            {
                message = $"The maximum length of the '{param}' parameter in UTF8 is {(bufferLen - 1)}.";
                ThrowErrorBackToNode(env, message);
                return false;
            }

            unsafe
            {
                fixed (byte* p = buffer)
                {
                    status = NApi.GetValueStringUtf8(env, argv, p, (nuint)bufferLen, out pl);
                }
            }

            if (status != napi_status.napi_ok)
            {
                message = $"Unexpected napi-status getting the value of the parameter '{param}': {status}.";
                ThrowErrorBackToNode(env, message);
                return false;
            }

            // The returned UTF8 must not contain the trailing zero.
            bufferUsed = stringLen;
            return true;
        }

        private static bool GetParamAsString(nint env, nint argv, string name, Span<byte> buffer, out string value)
        {
            if (!GetParamAsUTF8(env, argv, name, buffer, out int bufferUsed))
            {
                value = "";
                return false;
            }

            value = Constants.UTF8Encoding.GetString(buffer[0..bufferUsed]);
            return true;
        }

        // -----------------------------------------------------------------------

        private static bool SetReturnUTF8(nint env, ReadOnlySpan<byte> returnValue, out nint result)
        {
            napi_status status;

            unsafe
            {
                fixed (byte* p = returnValue)
                {
                    status = NApi.CreateStringUtf8(env, p, (nuint)returnValue.Length, out result);
                }
            }

            if (status != napi_status.napi_ok)
            {
                ThrowErrorBackToNode(env, $"Unexpected napi-status the return value to a UTF8 string: {status}.");
                return false;
            }
            return true;
        }

        // -----------------------------------------------------------------------
        private static readonly SearchValues<byte> _s_ControlCharacters = SearchValues.Create(
                        "\u0000\u0001\u0002\u0003\u0004\u0005\u0006\u0007\u0008\u0009\u000A\u000B\u000C\u000D\u000E\u000F\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F"u8);

        private static ReadOnlySpan<byte> CheckForControlCharsAndTrim(ReadOnlySpan<byte> buff)
        {
            // Returns a zero length span if buff contains control characters or the value is all spaces.
            int ind = MemoryExtensions.IndexOfAny(buff, _s_ControlCharacters);
            if (ind >= 0)
            {
                return default;
            }
            return MemoryExtensions.Trim(buff, (byte)' ');
        }

        #endregion

        #region Node Method Initialisation

        [UnmanagedCallersOnly(EntryPoint = "napi_register_module_v1", CallConvs = [typeof(CallConvCdecl)])]
        public static unsafe nint Init(nint env, nint exports)
        {
            // ---------------------------------------------------------------------------------------
            // This method is only called once, when node loads the .Net DLL. It's main use is to
            // tell node what methods are available.
            //
            // The code must be threadsafe. It must not access class variables, these are initialised
            // by the start method.
            //
            // When this method is called the error logger is not be available.
            // --------------------------------------------------------------------------------------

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
                status = RegisterFunction(env, exports, name, &End);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "getExternalLink"u8;
                status = RegisterFunction(env, exports, name, &GetExternalLink);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "getInternalLink"u8;
                status = RegisterFunction(env, exports, name, &GetInternalLink);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "buildInfoWrite"u8;
                status = RegisterFunction(env, exports, name, &BuildInfoWrite);
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                return exports;

            RegisterFunctionFailed:
                string message = $"AstroDll initialisation failed registering the function '{Constants.UTF8Encoding.GetString(name)}', napi_status: {status}.";
                ThrowErrorBackToNode(env, message);
                return exports;
            }

            catch (Exception exc)
            {
                string message = $"AstroDll initialisation failed with an unexpected error.{Environment.NewLine}{exc.Message}";
                ThrowErrorBackToNode(env, message);
                return exports;
            }
        }

        private static unsafe napi_status RegisterFunction(nint env, nint exports, ReadOnlySpan<byte> name, delegate* unmanaged[Cdecl]<nint, nint, nint> callback)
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

        // ----------------------------------------------------------------------------------------
        // We don't expect errors to happen very often, so this code is not incredibly efficient,
        // and always allocates in managed memory rather than the stack. Stack allocations are not
        // used because we do not know how many stack allocations were done in calling methods.
        // Other methods in this class can do a lot of stack allocating.
        //
        // These methods are private for use by the exported methods of this class. Unexpected 
        // errors in library code (such as 'AstroCore') should propogate to the relevant exported
        // method. Unless an exception is caught and re-thrown. I need to be able to change the
        // implementation of these methods.
        // ----------------------------------------------------------------------------------------

        private static void ThrowExceptionBackToNode(nint env, Exception exception, string method)
        {
            // The error logger might not have been initialised, not a problem as a suitable 
            // message to be returned to node will still be created.
            ThrowErrorBackToNode(env, Logger.LogException(exception, method));
        }

        private static void ThrowErrorBackToNode(nint env, string message)
        {
            // Make sure there is a trailing binary zero so node knows where the message ends.
            // If the message contains binary zero (\u0000), it will be truncated. The message
            // ends with the FIRST BINARY ZERO.

            byte[]? rented = null;
            int maxByteCount = Constants.UTF8Encoding.GetByteCount(message);
            maxByteCount++;

            try
            {
                rented = ArrayPool<byte>.Shared.Rent(maxByteCount);
                int len = Encoding.UTF8.GetBytes(message, rented);
                rented[len] = 0;
                unsafe
                {
                    fixed (byte* p = rented)
                    {
                        // If this fails there is not a lot we can do.
                        NApi.ThrowError(env, null, p);
                    }
                }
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

