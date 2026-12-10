using System.Collections.Generic;

namespace Project.Core
{
    /// <summary>
    /// A tool that lists its live state for the debug overlay (F11) from an assembly the overlay cannot reference.
    /// Read only: no gameplay goes through it.
    /// </summary>
    public interface IDebugState
    {
        string DebugTitle { get; }
        IEnumerable<(bool ok, string label)> DebugLines { get; }
    }
}
