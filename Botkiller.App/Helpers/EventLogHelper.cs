using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;

namespace Botkiller.App.Helpers
{
    public sealed class EventLogHelper
    {
        public IList<string> ReadRecentEntries(string logName, int maxEntries)
        {
            var entries = new List<string>();

            try
            {
                var query = new EventLogQuery(logName, PathType.LogName)
                {
                    ReverseDirection = true,
                    TolerateQueryErrors = true
                };

                using (var reader = new EventLogReader(query))
                {
                    while (entries.Count < maxEntries)
                    {
                        using (var record = reader.ReadEvent())
                        {
                            if (record == null)
                            {
                                break;
                            }

                            var level = record.LevelDisplayName ?? "Info";
                            var provider = record.ProviderName ?? "Unknown";
                            var time = record.TimeCreated.HasValue ? record.TimeCreated.Value.ToString("u", CultureInfo.InvariantCulture) : string.Empty;
                            string message;

                            try
                            {
                                message = record.FormatDescription();
                            }
                            catch
                            {
                                message = string.Empty;
                            }

                            entries.Add(string.Format(CultureInfo.InvariantCulture, "[{0}] {1} {2} ({3}) {4}", record.Id, time, provider, level, (message ?? string.Empty).Replace(Environment.NewLine, " ").Trim()));
                        }
                    }
                }
            }
            catch
            {
                return entries;
            }

            return entries;
        }
    }
}