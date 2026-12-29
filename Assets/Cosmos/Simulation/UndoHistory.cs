using System;
using System.Collections.Generic;

namespace Cosmos.Simulation
{
    /// <summary>Simulation settings an undo step can bring back (time speed, accuracy, collisions).</summary>
    public sealed class SettingsState
    {
        public double Speed;
        public int PhysicsAccuracy;
        public bool Collisions;
    }

    /// <summary>One reversible step: either a world snapshot or a settings change (never both).</summary>
    public sealed class HistoryEntry
    {
        public string Label = "";
        public WorldSnapshot World;
        public SettingsState Settings;
        public int SelectedId = -1;
    }

    /// <summary>
    /// Undo/redo stacks. Callers record the state BEFORE a change. Repeated changes with the same key inside
    /// <see cref="CoalesceSeconds"/> (a slider being dragged) count as one step.
    /// </summary>
    public sealed class UndoHistory
    {
        public const double CoalesceSeconds = 1.0;
        public int Capacity = 100;

        readonly List<HistoryEntry> undo = new List<HistoryEntry>();
        readonly List<HistoryEntry> redo = new List<HistoryEntry>();
        string lastKey;
        double lastTime;

        public int UndoCount { get { return undo.Count; } }
        public int RedoCount { get { return redo.Count; } }
        public string UndoLabel { get { return undo.Count > 0 ? undo[undo.Count - 1].Label : null; } }
        public string RedoLabel { get { return redo.Count > 0 ? redo[redo.Count - 1].Label : null; } }

        /// <summary>Returns true if a new step was added (false when merged into the previous one).</summary>
        public bool Record(string key, double now, Func<HistoryEntry> capture)
        {
            if (key != null && key == lastKey && undo.Count > 0 && redo.Count == 0 && now - lastTime <= CoalesceSeconds)
            {
                lastTime = now;
                return false;
            }
            Push(capture());
            lastKey = key;
            lastTime = now;
            return true;
        }

        public void Push(HistoryEntry before)
        {
            undo.Add(before);
            while (undo.Count > Capacity) undo.RemoveAt(0);
            redo.Clear();
            lastKey = null;
        }

        /// <summary>The next change starts a new step even if it has the same key.</summary>
        public void Break() { lastKey = null; }

        /// <summary>Returns the state to restore, or null. <paramref name="captureCurrent"/> snapshots "now" for redo.</summary>
        public HistoryEntry Undo(Func<HistoryEntry, HistoryEntry> captureCurrent) { return Step(undo, redo, captureCurrent); }

        public HistoryEntry Redo(Func<HistoryEntry, HistoryEntry> captureCurrent) { return Step(redo, undo, captureCurrent); }

        HistoryEntry Step(List<HistoryEntry> from, List<HistoryEntry> to, Func<HistoryEntry, HistoryEntry> captureCurrent)
        {
            if (from.Count == 0) return null;
            HistoryEntry e = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            to.Add(captureCurrent(e));
            lastKey = null;
            return e;
        }

        public void Clear() { undo.Clear(); redo.Clear(); lastKey = null; }
    }
}
