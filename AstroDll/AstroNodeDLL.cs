// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore;
using RnoSoft.AstroCore.BuildInfo;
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
        // ===========================================================================================
        // December 2026 Version.
        //
        // When converting my 'retired not out' website to Astro, I hit problems with TypeScript and
        // Node.js. Problems understanding how it all worked. I couldn't work out how to do
        // things in Node that are easy in .Net. Loading collections is single-threaded, one after
        // the other. Node.js and Asto seem to be single-threaded. I have a six-CPU development box;
        // each CPU can run two threads. It should be possible to load collections in parallel, easy
        // with .Net. Debugging Node code is difficult. Thanks to Visual Studio, debugging .Net code
        // is fairly easy. I also started to be concerned about Nodes efficiency. 
        //
        // I thought it would be nice to be able to drop into .Net code. Researching calling .Net code
        // from Node led me to this blog post:
        // 
        //     https://devblogs.microsoft.com/dotnet/writing-nodejs-addons-with-dotnet-native-aot/
        // 
        // A big problem is the overhead of calling .Net methods from Node. All parameters need to be
        // passed between the two environments. This is an overhead. Strings in Node are held in
        // UTF16. Strings in .Net are also held in UTF16. To pass a string Node converts it to UTF8
        // and .Net converts it back to UTF16.
        //
        // Thinking it trough, I realised that I might not need to convert strings back to UTF16 in
        // .Net, I could work with the UTF8 version. More importantly, I could use 512 bytes of the
        // stack for the UTF8 values. Saving memory allocations.
        // 
        // Thanks to the IAlternateEqualityComparer<ReadOnlySpan<byte> interface I could use UTF8 
        // strings in a dictionary. For the links dictionary, I would usually use a string key (the
        // name) and a string value (the location). Using the interface I was able to create a links
        // dictionary using just UTF8 byte arrays and spans. The file containing the links is in
        // UTF8. I read the entire file contents into a byte array (the only memory allocation), the
        // dictionary keys and values referenced locations in the array. Very, very few memory
        // allocations were used when creating the links dictionary. The dictionary code is in the
        // Links subdirectory of the AstroDoNet project.
        //
        // In node, number are held as floating point numbers. 99.9% of the numbers in my website
        // are integers. Seems to be a tad inefficient to hold integers as floating points. Having
        // to convert them to integer before use, and may be back again.
        //
        // The .Net code can be compiled ahead of time (AOT) saving the need to compile a method
        // the first time it is executed. The equivalent code in Node needs to be compiled. From
        // TypeScript to Java Script to Assembly Code.
        //
        // I reached the conclusion, that with care .Net code could be more efficient. Even with the
        // overhead.
        //
        // There is a problem with memory overhead. This version of the Node DLL weighs in at 3.55MB.
        // Clearly, there will be an additional memory overhead when the code runs, managed memory,
        // etc. Given the power of machines these days, this is not a problem. Especially for my
        // development PC. My development machine has six-cpus that are easy to use in .Net. And
        // difficult to use in Node.
        //
        // Eventually I decided give it a try. This version, December 2026, has the following node
        // methods:
        //
        // Init             Called by node when it first loads the .Net DLL. The main aim of this
        //                  method is to tell Node what .net methods are available.
        //
        // Start            Called whenever an Astro build or server starts. It's an Astro integration
        //                  method. The call is setup in the 'astro.config.mjs' file. A call to this
        //                  method is made whenever Astro starts. The call is only made once.
        //                      
        // End              Called whenever an Astro build or server ends. It's an Astro integration
        //                  method. The call is setup in the 'astro.config.mjs' file. A call to this
        //                  method is made whenever Astro terminates. The call is only made once. It
        //                  is effectivly a dispose method. There is no guarantee the call will occur.
        //
        // BuildInfoWrite   Writes data to the build info file. 
        //
        // GetExternalLink  Gets the location of an external link and logs its use to the build info
        //                  file. 
        //
        // GetInternalLink  Gets the location of an internal link and logs its use to the build info
        //                  file. 
        //
        // -------------------------------------------------------------------------------------------
        // Unhandled Exceptions
        //
        // These are caught and logged in the node methods.
        //
        // The .Net code logs exception details to a file before throwing an error back to Node with
        // a simple error message. This approach allows more detailed exception logging. In the
        // future I might use queues to process data. An example of this is writing to the build
        // information file. In this version, the write is done in the node method. In the future the
        // writes could be queued for writing after the node method has returned. Some form of
        // logging is needed here because there is no way to pass an exception back to Node.
        //
        // The 'Logger' class in the 'AstroCore' project is used for logging errors.
        // -------------------------------------------------------------------------------------------
        // Thread Safty
        //
        // All node method code needs to be thread safe. Code within locks needs to be kept to a
        // minimum. At this time, I'm not sure if Node can call node methods from multiple threads at
        // the same time. In the Astro config file there is a paramater to allow multiple threads to
        // to build the web pages. The documentation advises against this. This is something to be 
        // researched. 
        // -------------------------------------------------------------------------------------------
        // Microsoft.JavaScript.NodeApi:
        //
        // This package contains all of the code needed to get and set properties and initialise the
        // DLL. The file 'NApi.cs' contains method definitions for the various Node API methods. All
        // of there methods return a napi-status enumerator value. If the value is napi-ok we assume
        // the call was successful otherwise we assume the call failed. If a call failed we throw
        // simpler error back to Node. At present nothing is written to the error log. More error data
        // might be available, for now we just ignore it.
        //
        // Node Api methods are only used in this class, to make it easier to make changes. Especially
        // if we need to report more of the NApi error info. At present (December 2026) there is no
        // .Net 11 version of this API.
        //
        // The Node Api documentation is here: https://nodejs.org/api/n-api.html.
        //
        // These methods require pointers to varuables, which means unsafe code. In future releases
        // of .Net (12 onwards) unsafe will change. For this reason unsafe regions have been kept to an
        // absolute minimum.
        //
        // https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/proposals/unsafe-evolution
        //
        // Care needs to be taken with strings. A binary zero needs to be added fo transmission. The
        // binary zero is not used by .Net and should be ignored. If a string contains a binery zero
        // within it, it will be truncated.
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

        #region Node Method Initialisation

        [UnmanagedCallersOnly(EntryPoint = "napi_register_module_v1", CallConvs = [typeof(CallConvCdecl)])]
        public static nint Init(nint env, nint exports)
        {
            // --------------------------------------------------------------------------------------
            // This method is only called once, when node loads the .Net DLL. It's main use is to
            // tell node what methods are available. Just the method, not the parameters.
            //
            // The code does not need to be threadsafe, it is only called once. It must not access
            // class variables, these are initialised by the start method.
            //
            // When this method is called the error logger is not be available. This should not be a
            // problem, the code is simple and should not throw exceptions. Simple errors can also be
            // thrown back to Node.
            // --------------------------------------------------------------------------------------

            try
            {
                napi_status status;
                ReadOnlySpan<byte> name;

                NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), ResolveDLLImport);

                name = "start"u8;
                unsafe
                {
                    status = RegisterFunction(env, exports, name, &Start);
                }
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "end"u8;
                unsafe
                {
                    status = RegisterFunction(env, exports, name, &End);
                }
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "getExternalLink"u8;
                unsafe
                {
                    status = RegisterFunction(env, exports, name, &GetExternalLink);
                }
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "getInternalLink"u8;
                unsafe
                {
                    status = RegisterFunction(env, exports, name, &GetInternalLink);
                }
                if (status != napi_status.napi_ok)
                {
                    goto RegisterFunctionFailed;
                }

                name = "buildInfoWrite"u8;
                unsafe
                {
                    status = RegisterFunction(env, exports, name, &BuildInfoWrite);
                }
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

        private static napi_status RegisterFunction(nint env, nint exports, ReadOnlySpan<byte> name, delegate* unmanaged[Cdecl]<nint, nint, nint> callback)
        {
            napi_status status;

            unsafe
            {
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
                message = Logger.Setup(DateTime.Now, _directoryLogs);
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
                    message = BuildInfo.Setup(_directoryWebsiteDatabase, _site);
                    if (message.Length > 0)
                    {
                        goto NapiMessage;
                    }
                    BuildInfo.WriteInfo("mode"u8, mde);
                    BuildInfo.WriteInfo("dir.website.database"u8, drd);
                    BuildInfo.WriteInfo("dir.logs"u8, drl);
                    BuildInfo.WriteInfo("site"u8, ste);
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
            BuildInfo.Dispose();
            Logger.Dispose();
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
                    BuildInfo.Dispose();
                }

                Logger.Dispose();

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

                if (_mode == Mode.Build)
                {
                    BuildInfo.WriteInfo(buf[0..used]);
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
                    BuildInfo.WriteInfo("link.external"u8, name, slug);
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
                    BuildInfo.WriteInfo("link.internal"u8, name, slug);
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

        #region Error Handling

        // ----------------------------------------------------------------------------------------
        // We don't expect errors to happen very often, so this code is not incredibly efficient,
        // and always allocates in managed memory rather than the stack. Stack allocations are not
        // used because we do not know how many stack allocations were done in calling methods.
        // Other methods in this class can do a lot of stack allocating.
        //
        // These methods are private for use by the node methods of this class. Unexpected errors
        // in library code (such as 'AstroCore') should propogate to the relevant node method.
        // Unless an exception is caught and re-thrown. 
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

