// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

namespace RnoSoft.AstroCore.BuildInfo
{
    public static class BuildInfo
    {
        // --------------------------------------------------------------------------------------------
        // The build info file contains information about the website build. For example, internal
        // and external link usage. 
        //
        // This code needs to be efficient, a lot of messages could be written to it.
        //
        // The 'Setup' method must be called in the 'start' node method to create and open the build
        // info file. The code in this method does not know if we are running in server or build mode,
        // it assumes we are. It's up to the calling code to only call methods on this class if we 
        // are running in build mode. When the file is opened, a 'build.start' info message is written
        // to it.
        //
        // The 'Dispose' method must be called in the 'end' node method to close the build info file.
        // Before the file is closed a 'build.end' info message is written to it. If this message does
        // not exist at the end of the file, 'Dispose' was not called (probably because the end node
        // method was not called) or it failed. The file is unusable.
        //
        // Unlike the logger class, writes to the file are not fully flushed until 'Dispose' is called.
        //
        // This version writes messages to a filestream with a buffer size of 8192 bytes. This is
        // probably efficient for small websites. It might not be for large websites. A faster way
        // would be to use a queue to write to the file. The node method can then return before 
        // the message is actually writtn.
        //
        // I guess this should have been a class, it just got written this way, there is only one
        // info file for all node methods. The idea is that only node methods can write build info.
        // It is impossible to have a dispose method on the node methods class. Calls to the 'End' node
        // method are done from astro code, there is no guarantee it will be called. If not called,
        // there is no cleardown.
        //
        // All methods in this class must be thread safe. 
        // --------------------------------------------------------------------------------------------

        private readonly static Lock _lock = new();
        private static FileStream? _writer = null;



        public static string Setup(string websiteDatabaseDirectory, string site)
        {
            try
            {
                lock (_lock)
                {
                    if (_writer is not null)
                    {
                        return "The build info file is already open.";
                    }

                    string d = Path.Join(websiteDatabaseDirectory, "BuildInfo", site);
                    if (!Directory.Exists(d))
                    {
                        Directory.CreateDirectory(d);
                    }
                    _writer = new FileStream(Path.Join(d, "buildinfo.txt"), FileMode.Create, FileAccess.Write, FileShare.Read, 8192, FileOptions.SequentialScan);
                    WriteInfo("build.start"u8, Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss.fffffff")));
                    return "";
                }
            }

            catch (Exception exc)
            {
                return $"Unexpected error opening the build info file: website database directory = '{websiteDatabaseDirectory}'; site = '{site}'.{Environment.NewLine}{exc.Message}";
            }


        }



        public static void Dispose()
        {
            lock (_lock)
            {
                if (_writer is not null)
                {
                    WriteInfo("build.end"u8, Constants.UTF8Encoding.GetBytes(DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss.fffffff")));
                    _writer.Flush();
                    _writer.Dispose();
                    _writer = null;
                }
            }
        }



        public static void WriteInfo(ReadOnlySpan<byte> message)
        {
            if (_writer is null)
            {
                throw new InvalidOperationException("The build info file has not been opened, either setup was not called or we are not running in build mode.");
            }

            lock (_lock)
            {
                _writer.Write(message);
                _writer.Write(Constants.NewLineUTF8.Span);
            }
        }

        public static void WriteInfo(ReadOnlySpan<byte> messageKey, ReadOnlySpan<byte> messageText)
        {
            if (_writer is null)
            {
                throw new InvalidOperationException("The build info file has not been opened, either setup was not called or we are not running in build mode.");
            }

            lock (_lock)
            {
                _writer.Write(messageKey);
                _writer.WriteByte((byte)':');
                _writer.Write(messageText);
                _writer.Write(Constants.NewLineUTF8.Span);
            }
        }

        public static void WriteInfo(ReadOnlySpan<byte> messageKey, ReadOnlySpan<byte> messageTextOne, ReadOnlySpan<byte> messageTextTwo)
        {
            if (_writer is null)
            {
                throw new InvalidOperationException("The build info file has not been opened, either setup was not called or we are not running in build mode.");
            }

            lock (_lock)
            {
                _writer.Write(messageKey);
                _writer.WriteByte((byte)':');
                _writer.Write(messageTextOne);
                _writer.WriteByte((byte)';');
                _writer.Write(messageTextTwo);
                _writer.Write(Constants.NewLineUTF8.Span);
            }
        }
    }
}
