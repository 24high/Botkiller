using System.Collections.Generic;

namespace Botkiller.App.Models
{
    public sealed class ScheduledTaskInfo
    {
        public ScheduledTaskInfo()
        {
            TriggerKinds = new List<string>();
        }

        public string Name { get; set; }

        public string Path { get; set; }

        public bool Enabled { get; set; }

        public bool Hidden { get; set; }

        public string State { get; set; }

        public string Author { get; set; }

        public string Description { get; set; }

        public string ActionSummary { get; set; }

        public string UserContext { get; set; }

        public List<string> TriggerKinds { get; private set; }

        public string Xml { get; set; }
    }
}