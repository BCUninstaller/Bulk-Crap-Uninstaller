using System.Collections.Generic;

namespace BulkCrapUninstaller.Functions.Tracking
{
    /// <summary>
    ///     Avalonia stand-in for the WinForms UsageTracker component. Usage statistics (launch count and the
    ///     anonymous report infrastructure in UsageManager) keep working; only the WinForms control-event hooks are
    ///     not available because the UI controls are not WinForms controls anymore.
    /// </summary>
    public sealed class UsageTracker
    {
        private readonly List<EventHook> _hooks = new();

        internal IEnumerable<EventHook> Hooks => _hooks;

        /// <summary>Registers this tracker with the usage manager (it will be serialized on shutdown).</summary>
        public void Register()
        {
            UsageManager.Trackers.Add(this);
        }
    }
}
