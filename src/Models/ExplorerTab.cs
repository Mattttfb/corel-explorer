using System;
using System.Collections.Generic;
using System.IO;

namespace CorelExplorer.Models
{
    public sealed class ExplorerTab
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string CurrentPath { get; set; }
        public bool IsPinned { get; set; }
        public bool IsHistoryView { get; set; }
        public string FilterKey { get; set; }
        public string DateFilterKey { get; set; }
        public DateTime? CustomDateFrom { get; set; }
        public DateTime? CustomDateTo { get; set; }
        public string SizeFilterKey { get; set; }
        public string HistoryFilterKey { get; set; }
        public string SearchQuery { get; set; }
        public Stack<string> BackStack { get; private set; }
        public Stack<string> ForwardStack { get; private set; }

        public ExplorerTab()
        {
            Id = Guid.NewGuid().ToString("N");
            FilterKey = "all";
            DateFilterKey = "all";
            SizeFilterKey = "all";
            HistoryFilterKey = "all";
            SearchQuery = string.Empty;
            BackStack = new Stack<string>();
            ForwardStack = new Stack<string>();
        }

        public bool HasActiveFilters()
        {
            if (IsHistoryView)
            {
                return !string.Equals(HistoryFilterKey, "all", StringComparison.OrdinalIgnoreCase) ||
                       !string.IsNullOrWhiteSpace(SearchQuery);
            }

            return !string.Equals(FilterKey, "all", StringComparison.OrdinalIgnoreCase) ||
                   !string.Equals(DateFilterKey, "all", StringComparison.OrdinalIgnoreCase) ||
                   !string.Equals(SizeFilterKey, "all", StringComparison.OrdinalIgnoreCase) ||
                   !string.IsNullOrWhiteSpace(SearchQuery);
        }

        public void UpdateTitleFromPath()
        {
            if (IsHistoryView)
            {
                Title = "Histórico";
                return;
            }

            if (string.IsNullOrEmpty(CurrentPath))
            {
                Title = "Computador";
                return;
            }

            string trimmed = CurrentPath.TrimEnd('\\', '/');
            if (trimmed.Length == 2 && trimmed[1] == ':')
            {
                Title = "Disco (" + trimmed + ")";
                return;
            }

            if (trimmed.StartsWith("\\\\"))
            {
                string withoutSlashes = trimmed.TrimStart('\\');
                string[] parts = withoutSlashes.Split('\\');
                if (parts.Length == 2)
                {
                    Title = parts[0] + "\\" + parts[1];
                    return;
                }
            }

            string name = Path.GetFileName(trimmed);
            Title = string.IsNullOrEmpty(name) ? CurrentPath : name;
        }
    }
}
