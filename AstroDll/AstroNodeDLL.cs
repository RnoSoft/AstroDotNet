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
            // None of these parameters can be more than 512 UTF8 bytes long.
            //
            // When this method is called, error logging is not available until the loggers CreateLogDirectory
            // method is succesfully called. 
            // ------------------------------------------------------------------------------------------------

            const int ParamCount = 4;

            try
            {
                string message;
                Span<nint> parameterInfo = stackalloc nint[ParamCount];

                if (!GetParameterInfo(env, info, "Start", ParamCount, parameterInfo))
                {
                    return 0;
                }

                Span<byte> buf = stackalloc byte[512];

                // Create the log directory first so that we are able to log unhandled exceptions.
                if (!GetParamAsString(env, parameterInfo[2], "Start(DirectoryLogs)", buf, out _directoryLogs))
                {
                    return 0;
                }
                message = Logger.CreateLogDirectory(DateTime.Now, _directoryLogs);
                if (message.Length > 0)
                {
                    goto NapiMessage;
                }

                if (!GetParamAsUTF8(env, parameterInfo[0], "Start(Mode)", buf, out int bufUsed))
                {
                    return 0;
                }
                switch (bufUsed)
                {
                    case 5 when MemoryExtensions.SequenceEqual(buf[0..bufUsed], "build"u8):
                        _mode = Mode.Build;
                        break;
                    case 6 when MemoryExtensions.SequenceEqual(buf[0..bufUsed], "server"u8):
                        _mode = Mode.Server;
                        break;
                    default:
                        message = "The 'Start(Mode)' parameter value must be 'server' or 'build' (case sensitive).";
                        goto NapiMessage;
                }

                if (!GetParamAsString(env, parameterInfo[1], "Start(DirectoryWebsiteDatabase)", buf, out _directoryWebsiteDatabase))
                {
                    return 0;
                }

                if (!GetParamAsString(env, parameterInfo[3], "Start(Site)", buf, out _site))
                {
                    return 0;
                }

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

                //if (_mode == Mode.Build)
                //{
                //    // We only write buld information if we are in build mode.
                //    // Some managed strings are created here, can live with this, this method is only called once for a build.
                //    string d = Path.Join(_directoryWebsiteDatabase, "BuildInfo", _site);
                //    if (!Directory.Exists(d))
                //    {
                //        Directory.CreateDirectory(d);
                //    }
                //    string f = Path.Join(d, "buildinfo.txt");
                //    _buildInfo = new FileStream(f, FileMode.Create, FileAccess.Write, FileShare.Read, 8192);
                //    _buildInfo.Write("build.start: "u8);
                //    _buildInfo.Write(Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("u")));
                //    _buildInfo.Write(Constants.NewLineUTF8.Span);
                //    _buildInfo.Write("directory.website.database: "u8);
                //    _buildInfo.Write(wdd);
                //    _buildInfo.Write(Constants.NewLineUTF8.Span);
                //    _buildInfo.Write("directory.log: "u8);
                //    _buildInfo.Write(ld);
                //    _buildInfo.Write(Constants.NewLineUTF8.Span);
                //    _buildInfo.Write("site: "u8);
                //    _buildInfo.Write(site);
                //    _buildInfo.Write(Constants.NewLineUTF8.Span);
                //}

                return 0;
                // DO NOT CONTINUE UNLESS WE HAVE AN ERROR.

            NapiMessage:
                ThrowErrorBackToNode(env, message);
            }

            catch (Exception exc)
            {
                ThrowExceptionBackToNode(env, exc, "Start");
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
                // We only write buld information if we are in build mode.
                //if (_mode == Mode.Build)
                //{
                //    _buildInfo!.Write("build.end: "u8);
                //    _buildInfo.Write(Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("u")));
                //    _buildInfo.Write(Constants.NewLineUTF8.Span);
                //    _buildInfo.Flush();
                //    _buildInfo.Close();
                //    _buildInfo = null;
                //    return 0;
                //}

                _mode = Mode.Unknown;
                _directoryWebsiteDatabase = "";
                _directoryLogs = "";
                _site = "";
                _linksExternal = Links.NullLinksInternal;
                _linksInternal = Links.NullLinksInternal;
                if (_buildInfo is not null)
                {
                    _buildInfo.Flush();
                    _buildInfo.Dispose();
                }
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
        private static unsafe nint BuildInfoWrite(nint env, nint info)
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

        #region Node Method: GetExternalLink and GetInternalLink

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint GetExternalLink(nint env, nint info)
        {
            return GetLink(env, info, LinkType.External, _linksExternal, "GetExternalLink");
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint GetInternalLink(nint env, nint info)
        {
            return GetLink(env, info, LinkType.Internal, _linksInternal, "GetInternalLink");
        }
        private static unsafe nint GetLink(nint env, nint info, LinkType type, Links links, string method)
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
                ThrowExceptionBackToNode(env, ex, method);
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

        // -----------------------------------------------------------------------

        private static bool GetParamAsUTF8(nint env, nint argv, string param, Span<byte> buffer, out int bufferUsed)
        {
            nuint used;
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
                status = NApi.GetValueStringUtf8(env, argv, null, 0, out used);
            }
            if (status != napi_status.napi_ok)
            {
                message = $"Unexpected napi-status getting the length of the parameter '{param}': {status}.";
                ThrowErrorBackToNode(env, message);
                return false;
            }
            stringLen = (int)used;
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
                    status = NApi.GetValueStringUtf8(env, argv, p, (nuint)bufferLen, out used);
                }
            }

            if (status != napi_status.napi_ok)
            {
                message = $"Unexpected napi-status getting the value of the parameter '{param}': {status}.";
                ThrowErrorBackToNode(env, message);
                return false;
            }

            // The returned UTF8 must not contain the traiing zero.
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








        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe napi_status GetParameterInfoBufferContainsOneParam(nint env, nint info, int paramCount, Span<nuint> paramLengths, out nuint bufLength)
        {
            // -------------------------------------------------------------------------------------------
            // After a lot of thought I decided to aggressivly inline this method to make the Node methods 
            // as efficient as possible. Hopefully they can now make better use of available registers.
            // Remember, this code is compiled ahead of time (AOT).
            // -------------------------------------------------------------------------------------------

            nuint argc = (nuint)paramCount;
            nint* argv = stackalloc nint[paramCount];

            bufLength = 0;
            napi_status status = NApi.GetCallbackInfo(env, info, &argc, argv, null, null);
            if (status != napi_status.napi_ok)
            {
                return status;
            }
            if ((int)argc != paramCount)
            {
                throw new Exception($"The number of parameters is not as expected, expecting {paramCount}.");
            }

            for (int i = 0; i < paramCount; i++)
            {
                status = NApi.GetValueStringUtf8(env, argv[i], null, 0, out nuint len);
                if (status != napi_status.napi_ok)
                {
                    return status;
                }
                paramLengths[i] = len;
                if (len > bufLength)
                {
                    bufLength = len;
                }
            }

            return napi_status.napi_ok;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe napi_status GetParameterInfoBufferContainsManyParam(int paramCount, nint env, nint info, nint* argv, Span<nuint> paramLengths, out nuint bufLength)
        {
            // -------------------------------------------------------------------------------------------
            // After a lot of thought I decided to aggressivly inline this method to make the Node methods 
            // as efficient as possible. Hopefully they can now make better use of available registers.
            // Remember, this code is compiled ahead of time (AOT).
            // -------------------------------------------------------------------------------------------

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
            // -------------------------------------------------------------------------------------------
            // After a lot of thought I decided to aggressivly inline this method to make the Node methods 
            // as efficient as possible. Hopefully they can now make better use of available registers.
            // Remember, this code is compiled ahead of time (AOT).
            // -------------------------------------------------------------------------------------------

            // Returns a zero length span if buff contains control characters or the value is all spaces.
            int ind = MemoryExtensions.IndexOfAny(buff, _s_ControlCharacters);
            if (ind >= 0)
            {
                return default;
            }
            return MemoryExtensions.Trim(buff, (byte)' ');
        }

        #endregion
    }
}

