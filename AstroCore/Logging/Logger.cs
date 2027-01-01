// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Text;

namespace RnoSoft.AstroCore.Logging
{
    public static class Logger
    {
        // --------------------------------------------------------------------------------------------
        // The log file only contains unexpected .Net exceptions. It does not contain information and
        // warnings, these go to the build information file.
        //
        // It is asssumed that we will not get a lot of these so the code is not uber efficient.
        //
        // The log directory defaults to 'c:/Temp/Astro.Logs' and can be changed when the log directory
        // is created. Individual log files are stored in a subdirectory with the name 'yyyy-mm-dd'.
        // Individual log file names start with the 24 hour time: 'HH-error-log.txt'.
        //
        // The log file is opened the first time it is needed and remains open until the end node
        // method is called. At present log messages are written to the log file and the file is
        // immediately flushed to make sure they are not lost if the processs aborts. There are other
        // ways to do this that are much more efficient. For now we are assuming not many errors occur.
        // Once a node method has been written and properly tested, it should not throw unexpected
        // exceptions.
        //
        // The 'Setup' method must be called in the start node method to make sure the log directory
        // is a valid directory path. Invalid log directory errors cannot be logged to a log file, a
        // log file cannot be created.
        //
        // The 'Dispose' method must be called in the end node method to close the log file if it's
        // been opened.
        //
        // The logging code creates directories and files within the log directory. These directories 
        // will always be valid as they are specified in this code.
        //
        // For now, if we have an error while logging, it gets ignored. The error deatils are always
        // passed back to node.
        //
        // I guess this should have been a class, it just got written this way, there is only one
        // log for all node methods. The idea is that only node methods can catch and log unexpected
        // errors. It is impossible to have a dispose method on the node methods class. Calls to the
        // 'End' node method are done from astro code, there is no guarantee it will be called. If 
        // not called, there is no cleardown.
        //
        // All methods in this class must be thread safe. 
        // --------------------------------------------------------------------------------------------

        private readonly static Lock _lock = new();
        private static string _logDirectory = @"c:/Temp/Astro.Logs"; // Assumed to be a valid directory.
        private static FileStream? _logger = null;
        private static DateTime _astroStartTime;
        private static bool _logAvailable = false;



        public static void Setup(DateTime astroStartTime)
        {
            Setup(astroStartTime, _logDirectory);
        }
        
        public static string Setup(DateTime astroStartTime, string logDirectory)
        {
            try
            {
                lock (_lock)
                {
                    if (_logger is not null)
                    {
                        return "The log directory cannot be created, a log file has been opened.";
                    }

                    // Create the log directory to make sure it is valid
                    if (!Directory.Exists(logDirectory))
                    {
                        Directory.CreateDirectory(logDirectory);
                    }

                    _logDirectory = logDirectory;
                    _astroStartTime = astroStartTime;
                    _logAvailable = true;
                    return "";
                }
            }
            
            catch (Exception exc)
            {
                _logAvailable = false;
                return $"Unexpected error creating the log directory '{logDirectory}'.{Environment.NewLine}{exc.Message}";
            }
        }



        public static void Dispose()
        {
            lock (_lock)
            {
                _logAvailable = false;
                _logDirectory = @"c:/Temp/Astro.Logs";
                _astroStartTime = DateTime.MinValue;             
                if (_logger is not null)
                {
                    _logger.Flush();
                    _logger.Dispose();
                    _logger = null;
                }
            }
        }



        private static void LogMessage(byte[] utf8Message)
        {
            lock (_lock)
            {
                // Writing to the log file must be thread safe as the log file remains open. The
                // data written should also be flushed, the log file is not closed until the end
                // node method is called.

                if (_logger is null)
                {
                    string path = Path.Combine(_logDirectory, _astroStartTime.ToString("yyyy-MM-dd"));
                    if (!Directory.Exists(path))
                    {
                        Directory.CreateDirectory(path);
                    }
                    path= Path.Combine(path, _astroStartTime.ToString("HH") + "-error-log.txt");
                    _logger = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read, 4096, FileOptions.SequentialScan);
                }

                _logger.Write(utf8Message);
                _logger.Flush();
            }
        }



        public static string LogException (Exception exception, string method, string info = "")
        {
            // This method is only called from node methods. We return a message that can be
            // thrown back to node as an error. This method can be called before the log is
            // initialised in order to get the message to be returned to node.

            string when = DateTime.Now.ToString("dd/MMM/yyyy HH:mm:ss");
            StringBuilder sb = new(2048);

            if (_logAvailable)
            {
                try
                {
                    sb.Append('=', 80);
                    sb.AppendLine();
                    sb.Append(when);
                    sb.Append("; ");
                    sb.Append(method);

                    if (info.Length > 0)
                    {
                        sb.Append("; Info: '");
                        sb.Append(info);
                        sb.Append('\'');
                    }

                    if (exception is AggregateException aggExc)
                    {
                        sb.Append("; Unexpected Aggregate Exception:");
                        sb.AppendLine();
                        sb.AppendLine(exception.Message);
                        int i = 0;
                        foreach (Exception ex in aggExc.InnerExceptions)
                        {
                            i++;
                            sb.Append('-', 60);
                            sb.AppendLine();
                            sb.Append("Aggregate Exception ");
                            sb.Append(i);
                            sb.AppendLine(":");
                            AddException(sb, ex);
                        }
                    }
                    else
                    {
                        sb.Append("; Unexpected Exception:");
                        sb.AppendLine();
                        AddException(sb, exception);
                    }

                    LogMessage(Constants.UTF8Encoding.GetBytes(sb.ToString()));
                    sb.Clear();
                }
                catch
                {
                    // Ignore the error.
                }
            }

            // This should not throw, it is not complicated.
            sb.Append("Unexpected Exception in '");
            sb.Append(method);
            sb.Append('\'');
            if (info.Length > 0)
            {
                sb.Append("; Info: '");
                sb.Append(info);
                sb.Append('\'');
            }
            sb.AppendLine();
            sb.Append(exception.ToString());
            return sb.ToString();
        }

        private static void AddException(StringBuilder sb, Exception? exception)
        {
            while (exception is not null)
            {
                sb.Append(exception.ToString());
                sb.AppendLine();
                exception = exception.InnerException;
            } 
        }
    }
}
