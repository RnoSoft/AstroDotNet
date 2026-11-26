// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    public static unsafe partial class AstroDll
    {
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint Start(nint env, nint info)
        {
            try
            {
                lock (_lock)
                {
                    // This must be thread safe, so it is done in a lock. 
                    if (_state != State.NotInUse)
                    {
                        ThrowErrorBackToNode(env, $"AstroDll.Start(...): expecting the current state to be 'NotInUse'; current state = '{_state}'.");
                        return 0;
                    }
                    _state = State.Starting;
                }

                // Only one thread is executing this code, so it does not need to be in a lock. Because of the
                // state no other node method can execute, they will all fail. Exceptions in the methode code
                // are unlikely, when we have a error with the napi parameters we throw a NApiParameterException
                // error and then throw an error back to the caller in the catch block.

                int pi = -1;
                napi_status status;
                string message;
                int c = 3;
                nuint argc = (nuint)(c);
                nint* argv = stackalloc nint[c];

                status = NApi.GetCallbackInfo(env, info, &argc, argv, null, null);
                if (status != napi_status.napi_ok)
                {
                    message = "AstroDll Start(..): unexpected napi_status calling 'NApi.GetCallbackInfo'";
                    goto NapiParameterError;
                }
                if ((int)argc != 3)
                {
                    message = "AstroDll Start(..): expecting three arguments, the mode, the website database directory and the logging directory";
                    goto NapiParameterError;
                }

                nuint m = 0;
                Span<nuint> lengths = stackalloc nuint[c];
                for (int i = 0; i < c; i++)
                {
                    status = NApi.GetValueStringUtf8(env, argv[i], null, 0, out nuint len);
                    if (status != napi_status.napi_ok)
                    {
                        pi = i++;
                        message = "AstroDll Start(..): unexpected napi_status status getting the length of a parameter";
                        goto NapiParameterError;
                    }
                    len++;
                    lengths[i] = len;
                    if (len > m)
                    {
                        m = len;
                    }
                }

                if (m > 512)
                {
                    message = "AstroDll Start(..): the maximum length the mode, the website database directory or the logging directory parameter is 512 Utf8 bytes";
                    goto NapiParameterError;
                }
                Span<byte> buf = stackalloc byte[(int)m];

                m = lengths[0];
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
                        message = "AstroDll Start(..): the mode should be 'server' or 'build' (case sensetive); value = '" + _utf8Encoding.GetString(val) + "'";
                        goto NapiParameterError;
                }

                m = lengths[1];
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
                _websiteDatabaseDirectory = _utf8Encoding.GetString(buf[..((int)m - 1)]);

                m = lengths[2];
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
                _logDirectory = _utf8Encoding.GetString(buf[..((int)m - 1)]);

                _logFile = new FileStream(@"c:\temp\astro-log.txt", FileMode.Create, FileAccess.Write, FileShare.Read);
                if (_mode == Mode.Build)
                {
                    _logFile.Write("build.start: "u8);
                }
                else
                {
                    _logFile.Write("server.start: "u8);
                }
                _logFile.Write(_utf8Encoding.GetBytes(DateTime.Now.ToString("u")));
                _logFile.Write(_newLine);
                _logFile.Write("directory.website.database: "u8);
                _logFile.Write(_utf8Encoding.GetBytes(_websiteDatabaseDirectory));
                _logFile.Write(_newLine);
                _logFile.Write("directory.log: "u8);
                _logFile.Write(_utf8Encoding.GetBytes(_logDirectory));
                _logFile.Write(_newLine);
                _logFile.Flush();

                lock (_lock)
                {
                    // This must be thread safe, so it is done in a lock.
                    _state = State.Started;
                }
                return 0;

            NapiParameterError:
                ThrowErrorBackToNode(env, $"{message}; napi_status = {status}; parameter_index = {pi}.");
                lock (_lock)
                {
                    // This must be thread safe, so it is done in a lock.
                    _state = State.Failed;
                }
                return 0;
            }

            catch (Exception ex)
            {
                ThrowErrorBackToNode(env, ex);
                lock (_lock)
                {
                    // This must be thread safe, so it is done in a lock.
                    _state = State.Failed;
                }
                return 0;
            }
        }
    }
}
