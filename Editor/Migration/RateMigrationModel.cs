using System;
using System.Collections.Generic;
using System.Linq;

namespace Wagenheimer.RateControl.Editor.Migration
{
    /// <summary>State of one migration check.</summary>
    public enum MigrationState
    {
        /// <summary>Already in the modern shape; nothing to do.</summary>
        Done,
        /// <summary>The assistant can fix it on its own.</summary>
        AutoFix,
        /// <summary>Needs a human or an AI agent; precise instructions are generated.</summary>
        Manual,
        /// <summary>Advisory only; never blocks the migration.</summary>
        Info
    }

    public static class MigrationCategory
    {
        public const string Config  = "RateConfig";
        public const string Dialog  = "Rate Dialog (formRate)";
        public const string Scenes  = "Scenes & Prefabs";
        public const string Code    = "Code Call Sites";
        public const string Runtime = "Runtime Integration";
        public const string Cleanup = "Legacy Files";
        public const string Deps    = "Dependencies";

        public static readonly string[] Order = { Config, Dialog, Scenes, Code, Runtime, Cleanup, Deps };
    }

    /// <summary>One detected item: what was found, where, and how it gets resolved.</summary>
    public sealed class MigrationIssue
    {
        public string Id;
        public string Category;
        public string Title;
        public string Detail;
        public MigrationState State;

        /// <summary>Project-relative asset path this issue points at (for Ping / Open).</summary>
        public string AssetPath;
        /// <summary>1-based line in <see cref="AssetPath"/>, 0 when not applicable.</summary>
        public int Line;
        /// <summary>Code excerpt shown in the UI and in the AI instructions.</summary>
        public string Snippet;

        public readonly List<string> Facts = new();

        /// <summary>Automatic fix. Returns a human-readable log line, or throws on failure.</summary>
        public Func<string> Fix;

        /// <summary>Precise instruction for an AI agent / developer when the item is manual or the fix failed.</summary>
        public string AiInstruction;

        /// <summary>Lower runs first. Fixes that rewrite scripts run after asset edits, deletions last.</summary>
        public int FixOrder = 100;

        public bool IsPending => State == MigrationState.AutoFix || State == MigrationState.Manual;

        public MigrationIssue WithFacts(params string[] facts)
        {
            Facts.AddRange(facts.Where(f => !string.IsNullOrEmpty(f)));
            return this;
        }
    }

    public sealed class MigrationReport
    {
        public readonly List<MigrationIssue> Issues = new();
        public DateTime ScannedAt = DateTime.Now;

        /// <summary>True when the project shows any trace of the legacy in-house RateControl.</summary>
        public bool HasLegacyEvidence;

        public int AutoFixCount => Issues.Count(i => i.State == MigrationState.AutoFix);
        public int ManualCount  => Issues.Count(i => i.State == MigrationState.Manual);
        public int DoneCount    => Issues.Count(i => i.State == MigrationState.Done);
        public bool HasPending  => Issues.Any(i => i.IsPending);

        public IEnumerable<MigrationIssue> Pending => Issues.Where(i => i.IsPending);

        public MigrationIssue Add(MigrationIssue issue)
        {
            Issues.Add(issue);
            return issue;
        }
    }
}
