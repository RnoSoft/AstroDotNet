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
        private static nint End(nint env, nint info)
        {
            // This method does not have to be thread safe once the state has been checked. On entry the state
            // must be set to 'Started'. If not, the call is not allowed. If it is, the state is reset to
            // 'Ending'. When set to this value, all calls to node.js functions.
            //
            // Just before returning, the state is set to 'Ended' in a thread safe manner. Node.js functions
            // can no longer be called. This reset must be thread safe.

            try
            {
                lock (_lock)
                {
                    // This must be thread safe, so it is done in a lock.
                    if (_state != State.Started)
                    {
                        ThrowErrorBackToNode(env, "AstroDll.End(...): expecting the current state to be 'Started'; actual state: '" + _state.ToString() + "'.");
                        return 0;
                    }
                    _state = State.Ending;
                }

                if (_mode == Mode.Build)
                {
                    _logFile!.Write("build.end: "u8);
                }
                else
                {
                    _logFile!.Write("server.end: "u8);
                }
                _logFile.Write(_utf8Encoding.GetBytes(DateTime.Now.ToString("u")));
                _logFile.Write(_newLine);
                _logFile.Flush();
                _logFile.Close();

                lock (_lock)
                {
                    // This must be thread safe, so it is done in a lock.
                    _state = State.Ended;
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
