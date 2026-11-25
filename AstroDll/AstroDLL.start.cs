// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RnoSoft.AstroDLL
{
    public static unsafe partial class AstroDll
    {
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static nint Start(nint env, nint info)
        {
            // This method does not have to be thread safe once the state has been checked. On entry the state
            // must be set to 'NotInUse'. If not, the call is not allowed. If it is, the state is reset to
            // 'Starting'. When set to this value, all calls to node.js functions or End will fail.
            //
            // Just before returning, the state is set to 'Started' in a thread safe manner. Node.js functions
            // can then be called. This reset must also be thread safe.

            try
            {
                lock (_lock)
                {
                    // This must be threadsafe, so it is done in a lock.
                    if (_state != State.NotInUse)
                    {
                        ThrowErrorBackToNode(env, "AstroDll.Start(...): expecting the current state to be 'NotInUse'; actual state: '" + _state.ToString() + "'.");
                        return 0;
                    }
                    _state = State.Starting;
                }

                NodeMethodParametersStart parameters = new (env, info);
                _mode = parameters.Mode;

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
                _logFile.Write(_utf8Encoding.GetBytes(parameters.WebsiteDatabaseDirectory));
                _logFile.Write(_newLine);
                _logFile.Write("directory.log: "u8);
                _logFile.Write(_utf8Encoding.GetBytes(parameters.LogDirectory));
                _logFile.Write(_newLine);
                _logFile.Flush();

                parameters.Dispose();
                lock (_lock)
                {
                    // This must be thread safe, so it is done in a lock.
                    _state = State.Started;
                }
                return 0;
            }

            catch (NApiParameterException ex)
            {
                ThrowErrorBackToNode(env, ex.ToString());
                return 0;
            }

            catch (Exception ex)
            {
                lock (_lock)
                {
                    // This must be threadsafe, so it is done in a lock.
                    _state = State.Failed;
                }
                ThrowErrorBackToNode(env, ex);
                return 0;
            }
        }
    }
}
