// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using RnoSoft.AstroCore.Parameters;
using System.Text;
using static Microsoft.JavaScript.NodeApi.Runtime.JSRuntime;

namespace RnoSoft.AstroDLL
{
    public sealed class NodeMethodParametersStart : NodeMethodParameters
    {
        private readonly Mode _mode = Mode.Unknown;
        private readonly string _websiteDatabaseDirectory;
        private readonly string _logDirectory;


        public unsafe NodeMethodParametersStart(nint env, nint info) : base(0)
        {
            napi_status status;
            int c = 3;
            nuint argc = (nuint)(c);
            nint* argv = stackalloc nint[c];
            
            status = NApi.GetCallbackInfo(env, info, &argc, argv, null, null);
            if (status != napi_status.napi_ok)
            {
                throw new NApiParameterException($"AstroDll Start(..): unexpected napi_status calling 'NApi.GetCallbackInfo'.", status);
            }
            if ((int)argc != 3)
            {
                throw new NApiParameterException("AstroDll Start(..): expects three arguments: the mode, the website database directory and the logging directory.");
            }

            nuint m = 0;
            Span<nuint> lengths = stackalloc nuint[c];
            for (int i = 0; i < c; i++)
            {
                status = NApi.GetValueStringUtf8(env, argv[i], null, 0, out nuint len);
                if (status != napi_status.napi_ok)
                {
                    throw new NApiParameterException($"AstroDll Start(..): unexpected napi_status status getting the length of parameter {i}.", status);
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
                throw new NApiParameterException($"AstroDll Start(..): the maximum length the mode, the website database directory or the logging directory is 512 Utf8 bytes.");
            }
            Span<byte> buf = stackalloc byte[(int)m];

            m = lengths[0];
            fixed (byte* p = buf)
            {
                status = NApi.GetValueStringUtf8(env, argv[0], p, m, out _);
            }
            if (status != napi_status.napi_ok)
            {
                throw new NApiParameterException("AstroDll Start(..): unexpected napi_status status getting the mode.", status);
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
                    throw new NApiParameterException($"AstroDll Start(..) the mode should be 'server' or 'build' (case sensetive), supplied value: '{UnicodeEncoding.UTF8.GetString(val)}'.");
            }

            m = lengths[1];
            fixed (byte* p = buf)
            {
                status = NApi.GetValueStringUtf8(env, argv[1], p, m, out _);
            }
            if (status != napi_status.napi_ok)
            {
                throw new NApiParameterException("AstroDll Start(..): unexpected napi_status status getting the website database directory.", status);
            }
            val = buf[..((int)m - 1)];
            _websiteDatabaseDirectory = UnicodeEncoding.UTF8.GetString(val);

            m = lengths[2];
            fixed (byte* p = buf)
            {
                status = NApi.GetValueStringUtf8(env, argv[2], p, m, out _);
            }
            if (status != napi_status.napi_ok)
            {
                throw new NApiParameterException("AstroDll Start(..): unexpected napi_status status getting the log directory.", status);
            }
            val = buf[..((int)m - 1)];
            _logDirectory = UnicodeEncoding.UTF8.GetString(val);
        }


        public Mode Mode { get { return _mode; } }
        public string WebsiteDatabaseDirectory { get { return _websiteDatabaseDirectory; } }
        public string LogDirectory { get { return _logDirectory; } }
    }
}
