// --------------------------------------------
// This file is licensed under the MIT license.
// --------------------------------------------

using System.Text;

namespace RnoSoft.AstroCore.Logging
{
    public static  class Logger
    {
        // -------------------------------------------
        // All code in this class must be thread safe.
        // -------------------------------------------

        // We don't expect many unexpected exceptions, so this code is not uber efficint.

        private readonly static Lock _lock = new();
        private static string _logDirectory = @"c:/Temp/Astro.Logs";
        private static FileStream? _logger = null;

        public static string LogDirectory { get { return _logDirectory; } set { _logDirectory = value; } }

        public static DateTime LogException (Exception exception)
        {
            if (exception is null)
            {
                return DateTime.MinValue;
            }

            DateTime now = DateTime.Now;
            StringBuilder sb = new(1024);
            sb.Append('=', 80);
            sb.AppendLine();

            if (exception is AggregateException aggExc)
            {
                sb.Append("Aggregate Exception: ");
                sb.AppendLine(now.ToString("dd/MMM/yyyy HH:mm:ss.fffffff"));
                sb.AppendLine(exception.Message);
                sb.AppendLine();
                int i = 0;
                foreach (Exception ex in aggExc.InnerExceptions)
                {
                    i++;
                    sb.Append('-', 40);
                    sb.AppendLine();
                    sb.Append("Aggregate Exception ");
                    sb.Append(i);
                    sb.AppendLine(":");
                    AddException(sb, ex);
                }
            }
            else
            {
                sb.Append("Exception: ");
                sb.AppendLine(now.ToString("dd/MMM/yyyy HH:mm:ss.fffffff"));
                AddException(sb, exception);
            }

            byte[] message = Constants.UTF8Encoding.GetBytes(sb.ToString()); // Don't do this in the lock.
            lock (_lock)
            {
                // Writing to the log file must be thread safe. The data written should also be flushed
                // the log file is never closed. Note, we don't expect many unhandled exceptions.

                if (_logger is null)
                {
                    string path = Path.Combine(_logDirectory, now.ToString("yyyy-MMM-dd HH"));
                    if (!Directory.Exists(path))
                    {
                        Directory.CreateDirectory(path);
                    }
                    path = Path.Combine(path, "error-log.txt");
                    _logger = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read, 4096, FileOptions.SequentialScan);
                }
                _logger.Write(message);
                _logger.Flush();
            }

            return now;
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
