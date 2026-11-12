using System;

namespace Project.Core
{
    public enum DecisionSeverity { Info, Good, Warning, Error, Critical }

    public struct DecisionEntry
    {
        public double Time;
        public string Code;
        public string Detail;
        public DecisionSeverity Severity;
        public string Source;
    }

    /// <summary>
    /// Ring-buffer log of every player decision (grab, wrong extinguisher, door opened...).
    /// Feeds the evaluation report (FS-T3). Fixed capacity: no allocation when adding.
    /// </summary>
    public sealed class DecisionLog
    {
        public static DecisionLog Shared { get; } = new DecisionLog(1024);

        readonly DecisionEntry[] _buffer;
        int _start;
        int _count;

        public event Action<DecisionEntry> EntryAdded;

        /// <summary>Time source; runtime sets this to Time.timeAsDouble.</summary>
        public Func<double> Clock { get; set; }

        public int Count => _count;
        public int Capacity => _buffer.Length;
        public int TotalAdded { get; private set; }

        public DecisionLog(int capacity)
        {
            _buffer = new DecisionEntry[Math.Max(1, capacity)];
        }

        public DecisionEntry this[int index]
        {
            get
            {
                if (index < 0 || index >= _count) throw new ArgumentOutOfRangeException(nameof(index));
                return _buffer[(_start + index) % _buffer.Length];
            }
        }

        public void Add(string code, string detail = null, DecisionSeverity severity = DecisionSeverity.Info, string source = null)
        {
            var e = new DecisionEntry
            {
                Time = Clock != null ? Clock() : 0d,
                Code = code,
                Detail = detail,
                Severity = severity,
                Source = source
            };
            int index;
            if (_count < _buffer.Length)
            {
                index = (_start + _count) % _buffer.Length;
                _count++;
            }
            else
            {
                index = _start;
                _start = (_start + 1) % _buffer.Length;
            }
            _buffer[index] = e;
            TotalAdded++;
            EntryAdded?.Invoke(e);
        }

        public int CountBySeverity(DecisionSeverity severity)
        {
            int n = 0;
            for (int i = 0; i < _count; i++)
                if (_buffer[(_start + i) % _buffer.Length].Severity == severity) n++;
            return n;
        }

        public int CountByCode(string code)
        {
            int n = 0;
            for (int i = 0; i < _count; i++)
                if (string.Equals(_buffer[(_start + i) % _buffer.Length].Code, code, StringComparison.Ordinal)) n++;
            return n;
        }

        public void Clear()
        {
            _start = 0;
            _count = 0;
            TotalAdded = 0;
            Array.Clear(_buffer, 0, _buffer.Length);
        }
    }
}
