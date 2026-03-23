using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Text;

namespace ServerFood.Logging
{
    public sealed class AppFileLoggerProvider : ILoggerProvider
    {
        private readonly string _filePath;
        private readonly ConcurrentDictionary<string, AppFileLogger> _loggers = new();

        public AppFileLoggerProvider(string filePath)
        {
            _filePath = filePath;
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

            if (!File.Exists(filePath))
            {
                File.WriteAllText(filePath, string.Empty, Encoding.UTF8);
            }
        }

        public ILogger CreateLogger(string categoryName)
        {
            return _loggers.GetOrAdd(categoryName, name => new AppFileLogger(_filePath, name));
        }

        public void Dispose()
        {
            _loggers.Clear();
        }
    }

    internal sealed class AppFileLogger : ILogger
    {
        private static readonly object Sync = new();
        private readonly string _filePath;
        private readonly string _category;

        public AppFileLogger(string filePath, string category)
        {
            _filePath = filePath;
            _category = category;
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            return NullScope.Instance;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel != LogLevel.None;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            string message = formatter(state, exception);
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{logLevel}] [{_category}] {message}";

            if (exception is not null)
            {
                line += Environment.NewLine + exception;
            }

            lock (Sync)
            {
                File.AppendAllText(_filePath, line + Environment.NewLine, Encoding.UTF8);
            }
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
