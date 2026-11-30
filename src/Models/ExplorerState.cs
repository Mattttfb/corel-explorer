using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace CorelExplorer.Models
{
    [DataContract]
    public sealed class ExplorerState
    {
        [DataMember(Order = 1)]
        public List<SavedTab> Tabs { get; set; }

        [DataMember(Order = 2)]
        public int ActiveTabIndex { get; set; }

        [DataMember(Order = 3)]
        public List<FavoriteFolder> Favorites { get; set; }

        [DataMember(Order = 4)]
        public List<HistoryItem> History { get; set; }

        [DataMember(Order = 5)]
        public ViewPreferences Preferences { get; set; }

        [DataMember(Order = 6)]
        public int SchemaVersion { get; set; }

        public ExplorerState()
        {
            Tabs = new List<SavedTab>();
            Favorites = new List<FavoriteFolder>();
            History = new List<HistoryItem>();
            Preferences = new ViewPreferences();
            SchemaVersion = 2;
        }
    }

    [DataContract]
    public sealed class SavedTab
    {
        [DataMember(Order = 1)]
        public string Id { get; set; }

        [DataMember(Order = 2)]
        public string Title { get; set; }

        [DataMember(Order = 3)]
        public string Path { get; set; }

        [DataMember(Order = 4)]
        public bool IsPinned { get; set; }

        [DataMember(Order = 5)]
        public string FilterKey { get; set; }

        [DataMember(Order = 6)]
        public bool IsHistoryTab { get; set; }
    }

    [DataContract]
    public sealed class FavoriteFolder
    {
        [DataMember(Order = 1)]
        public string Id { get; set; }

        [DataMember(Order = 2)]
        public string Name { get; set; }

        [DataMember(Order = 3)]
        public string Path { get; set; }

        [DataMember(Order = 4)]
        public string ColorHex { get; set; }
    }

    [DataContract]
    public sealed class HistoryItem
    {
        [DataMember(Order = 1)]
        public string FullPath { get; set; }

        [DataMember(Order = 2)]
        public string FileName { get; set; }

        [DataMember(Order = 3)]
        public string Extension { get; set; }

        [DataMember(Order = 4)]
        public string LastAction { get; set; }

        [DataMember(Order = 5)]
        public string LastAccessedUtcIso { get; set; }

        [DataMember(Order = 6)]
        public int AccessCount { get; set; }

        [DataMember(Order = 7)]
        public bool IsPinned { get; set; }

        public DateTime GetAccessedLocalTime()
        {
            DateTime parsed;
            if (!string.IsNullOrEmpty(LastAccessedUtcIso) &&
                DateTime.TryParse(LastAccessedUtcIso, null, System.Globalization.DateTimeStyles.RoundtripKind, out parsed))
            {
                return parsed.ToLocalTime();
            }
            return DateTime.Now;
        }
    }

    [DataContract]
    public sealed class ViewPreferences
    {
        [DataMember(Order = 1)]
        public bool IsGridView { get; set; }

        [DataMember(Order = 2)]
        public double ThumbnailSize { get; set; }

        [DataMember(Order = 3)]
        public bool SidebarVisible { get; set; }

        [DataMember(Order = 4)]
        public double SidebarWidth { get; set; }

        [DataMember(Order = 5)]
        public bool PreviewVisible { get; set; }

        [DataMember(Order = 6)]
        public double PreviewHeight { get; set; }

        [DataMember(Order = 7)]
        public string SortBy { get; set; }

        [DataMember(Order = 8)]
        public bool SortAscending { get; set; }

        [DataMember(Order = 9)]
        public bool ShowHiddenFiles { get; set; }

        [DataMember(Order = 10)]
        public bool RecursiveSearch { get; set; }

        [DataMember(Order = 11)]
        public bool PreviewOnRight { get; set; }

        [DataMember(Order = 12)]
        public bool SectionFavoritesExpanded { get; set; }

        [DataMember(Order = 13)]
        public bool SectionQuickAccessExpanded { get; set; }

        [DataMember(Order = 14)]
        public bool SectionHistoryExpanded { get; set; }

        [DataMember(Order = 15)]
        public bool SectionDrivesExpanded { get; set; }

        public ViewPreferences()
        {
            ApplyDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ApplyDefaults();
        }

        private void ApplyDefaults()
        {
            IsGridView = true;
            ThumbnailSize = 104;
            SidebarVisible = true;
            SidebarWidth = 158;
            PreviewVisible = true;
            PreviewHeight = 148;
            SortBy = "Name";
            SortAscending = true;
            ShowHiddenFiles = false;
            RecursiveSearch = false;
            PreviewOnRight = false;
            SectionFavoritesExpanded = true;
            SectionQuickAccessExpanded = true;
            SectionHistoryExpanded = true;
            SectionDrivesExpanded = false;
        }
    }
}
