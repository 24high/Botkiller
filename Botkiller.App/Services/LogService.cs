using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Botkiller.App.Services
{
    public sealed class LogLineAppendedEventArgs : EventArgs
    {
        public LogLineAppendedEventArgs(string line)
        {
            Line = line ?? string.Empty;
        }

        public string Line { get; private set; }
    }

    public sealed class LogService
    {
        private const int MaxBufferedLines = 400;
        private readonly object syncRoot = new object();
        private readonly string logDirectory;
        private readonly Queue<string> recentLines = new Queue<string>();

        public LogService()
        {
            var baseDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Botkiller");
            logDirectory = Path.Combine(baseDirectory, "Logs");
            Directory.CreateDirectory(logDirectory);
            CurrentLogFilePath = Path.Combine(logDirectory, string.Format("Botkiller-{0:yyyyMMdd}.log", DateTime.UtcNow));
        }

        public string CurrentLogFilePath { get; private set; }

        public event EventHandler<LogLineAppendedEventArgs> LineWritten;

        public void Info(string message)
        {
            Write("INFO", message, null);
        }

        public void Warn(string message)
        {
            Write("WARN", message, null);
        }

        public void Error(string message, Exception exception = null)
        {
            Write("ERROR", message, exception);
        }

        public string ReadCurrentLog()
        {
            lock (syncRoot)
            {
                return File.Exists(CurrentLogFilePath) ? File.ReadAllText(CurrentLogFilePath, Encoding.UTF8) : string.Empty;
            }
        }

        public IList<string> GetRecentLines(int maxLines)
        {
            lock (syncRoot)
            {
                if (recentLines.Count == 0 && File.Exists(CurrentLogFilePath))
                {
                    foreach (var line in File.ReadAllLines(CurrentLogFilePath, Encoding.UTF8).Reverse().Take(Math.Max(1, maxLines)).Reverse())
                    {
                        EnqueueRecentLine(line);
                    }
                }

                var skip = Math.Max(0, recentLines.Count - Math.Max(1, maxLines));
                return recentLines.Skip(skip).ToList();
            }
        }

        private void Write(string level, string message, Exception exception)
        {
            var line = string.Format("[{0:O}] [{1}] {2}", DateTime.UtcNow, level, message ?? string.Empty);
            if (exception != null)
            {
                line = line + Environment.NewLine + exception;
            }

            lock (syncRoot)
            {
                File.AppendAllText(CurrentLogFilePath, line + Environment.NewLine, Encoding.UTF8);
                EnqueueRecentLine(line);
            }

            var handler = LineWritten;
            if (handler != null)
            {
                handler(this, new LogLineAppendedEventArgs(line));
            }
        }

        private void EnqueueRecentLine(string line)
        {
            recentLines.Enqueue(line ?? string.Empty);
            while (recentLines.Count > MaxBufferedLines)
            {
                recentLines.Dequeue();
            }
        }
    }
}