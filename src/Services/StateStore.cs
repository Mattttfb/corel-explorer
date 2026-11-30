using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using CorelExplorer.Models;

namespace CorelExplorer.Services
{
    public sealed class StateStore
    {
        public const int CurrentSchemaVersion = 2;
        public const string ServerRootPath = @"\\192.168.18.66\d";
        public const string ServerArtesPath = @"\\192.168.18.66\d\01 - TRABALHOS REALIZADOS - SETOR DE ARTES";
        public const string ServerImpressaoPath = @"\\192.168.18.66\d\02 - ARQUIVOS PARA IMPRIMIR - SETOR DE IMPRESSÃO";

        private const int MaxUnpinnedHistory = 200;
        private readonly object _sync = new object();
        private readonly string _stateFilePath;

        public string StateFilePath
        {
            get { return _stateFilePath; }
        }

        public StateStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "CorelExplorer",
                "state.json"))
        {
        }

        public StateStore(string customStateFilePath)
        {
            _stateFilePath = customStateFilePath;
        }

        public ExplorerState Load()
        {
            lock (_sync)
            {
                ExplorerState loaded = null;
                bool loadedFromDisk = false;

                if (File.Exists(_stateFilePath))
                {
                    try
                    {
                        byte[] bytes = File.ReadAllBytes(_stateFilePath);
                        using (MemoryStream ms = new MemoryStream(bytes))
                        {
                            DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ExplorerState));
                            loaded = serializer.ReadObject(ms) as ExplorerState;
                            loadedFromDisk = loaded != null;
                        }
                    }
                    catch
                    {
                        loaded = null;
                    }
                }

                if (loaded == null)
                {
                    loaded = CreateDefaultState();
                }

                NormalizeState(loaded);
                bool migrated = MigrateState(loaded);

                if (migrated && loadedFromDisk)
                {
                    SaveInternal(loaded);
                }

                return loaded;
            }
        }

        public void Save(ExplorerState state)
        {
            if (state == null)
            {
                return;
            }

            lock (_sync)
            {
                SaveInternal(state);
            }
        }

        private void SaveInternal(ExplorerState state)
        {
            try
            {
                string dir = Path.GetDirectoryName(_stateFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json;
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(ExplorerState));
                    serializer.WriteObject(ms, state);
                    json = Encoding.UTF8.GetString(ms.ToArray());
                }

                string tempPath = _stateFilePath + ".tmp";
                File.WriteAllText(tempPath, json, new UTF8Encoding(false));
                File.Copy(tempPath, _stateFilePath, true);
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Persistence failure must never crash CorelDRAW host
            }
        }

        public static string GetDefaultStartFolder()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(docs) && Directory.Exists(docs))
            {
                return docs;
            }

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop))
            {
                return desktop;
            }

            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        private static ExplorerState CreateDefaultState()
        {
            ExplorerState state = new ExplorerState();
            state.SchemaVersion = CurrentSchemaVersion;

            // Primary server folders at top of Favorites
            PrependFavoriteIfMissing(state.Favorites, "Setor de Artes", ServerArtesPath, "#2D8CEB", 0);
            PrependFavoriteIfMissing(state.Favorites, "Setor de Impressão", ServerImpressaoPath, "#10B981", 1);
            PrependFavoriteIfMissing(state.Favorites, "Servidor D (66)", ServerRootPath, "#F59E0B", 2);

            AddDefaultFavorite(state.Favorites, "Área de Trabalho",
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "#3B82F6");
            AddDefaultFavorite(state.Favorites, "Documentos",
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "#10B981");
            AddDefaultFavorite(state.Favorites, "Downloads",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), "#F59E0B");
            AddDefaultFavorite(state.Favorites, "Imagens",
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "#EC4899");

            state.Tabs.Add(new SavedTab
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = "Setor de Artes",
                Path = ServerArtesPath,
                IsPinned = false,
                FilterKey = "all",
                IsHistoryTab = false
            });
            state.Tabs.Add(new SavedTab
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = "Setor de Impressão",
                Path = ServerImpressaoPath,
                IsPinned = false,
                FilterKey = "all",
                IsHistoryTab = false
            });
            state.ActiveTabIndex = 0;

            return state;
        }

        private static bool MigrateState(ExplorerState state)
        {
            if (state.SchemaVersion >= CurrentSchemaVersion)
            {
                return false;
            }

            if (state.SchemaVersion < 2)
            {
                int insertAt = 0;
                if (PrependFavoriteIfMissing(state.Favorites, "Setor de Artes", ServerArtesPath, "#2D8CEB", insertAt))
                {
                    insertAt++;
                }
                if (PrependFavoriteIfMissing(state.Favorites, "Setor de Impressão", ServerImpressaoPath, "#10B981", insertAt))
                {
                    insertAt++;
                }
                PrependFavoriteIfMissing(state.Favorites, "Servidor D (66)", ServerRootPath, "#F59E0B", insertAt);

                // If user only had the single initial default Desktop/Documents tab, add server tabs cleanly
                if (state.Tabs.Count == 1 && !state.Tabs[0].IsHistoryTab)
                {
                    string onlyPath = NormalizePath(state.Tabs[0].Path);
                    string desktop = NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                    string docs = NormalizePath(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

                    if (string.Equals(onlyPath, desktop, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(onlyPath, docs, StringComparison.OrdinalIgnoreCase))
                    {
                        state.Tabs.Insert(0, new SavedTab
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Title = "Setor de Artes",
                            Path = ServerArtesPath,
                            IsPinned = false,
                            FilterKey = "all",
                            IsHistoryTab = false
                        });
                        state.Tabs.Insert(1, new SavedTab
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Title = "Setor de Impressão",
                            Path = ServerImpressaoPath,
                            IsPinned = false,
                            FilterKey = "all",
                            IsHistoryTab = false
                        });
                        state.ActiveTabIndex = 0;
                    }
                }

                // Upgrade v1 layout dimensions to cleaner compact v2 defaults
                if (state.Preferences.SidebarWidth >= 170)
                {
                    state.Preferences.SidebarWidth = 158;
                }
                if (state.Preferences.PreviewHeight >= 150 && state.Preferences.PreviewHeight <= 210)
                {
                    state.Preferences.PreviewHeight = 148;
                }
                if (Math.Abs(state.Preferences.ThumbnailSize - 124) < 0.1)
                {
                    state.Preferences.ThumbnailSize = 104;
                }

                state.Preferences.SectionFavoritesExpanded = true;
                state.Preferences.SectionQuickAccessExpanded = true;
                state.Preferences.SectionHistoryExpanded = true;
                state.Preferences.SectionDrivesExpanded = false;
            }

            state.SchemaVersion = CurrentSchemaVersion;
            return true;
        }

        private static bool PrependFavoriteIfMissing(List<FavoriteFolder> list, string name, string path, string colorHex, int insertIndex)
        {
            string norm = NormalizePath(path);
            bool exists = list.Any(f => string.Equals(NormalizePath(f.Path), norm, StringComparison.OrdinalIgnoreCase));
            if (exists)
            {
                return false;
            }

            int idx = Math.Max(0, Math.Min(insertIndex, list.Count));
            list.Insert(idx, new FavoriteFolder
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Path = norm,
                ColorHex = colorHex
            });
            return true;
        }

        private static void AddDefaultFavorite(List<FavoriteFolder> list, string name, string path, string colorHex)
        {
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
            {
                PrependFavoriteIfMissing(list, name, path, colorHex, list.Count);
            }
        }

        private static void NormalizeState(ExplorerState state)
        {
            if (state.Tabs == null) state.Tabs = new List<SavedTab>();
            if (state.Favorites == null) state.Favorites = new List<FavoriteFolder>();
            if (state.History == null) state.History = new List<HistoryItem>();
            if (state.Preferences == null) state.Preferences = new ViewPreferences();

            if (state.Preferences.ThumbnailSize < 64 || state.Preferences.ThumbnailSize > 220)
            {
                state.Preferences.ThumbnailSize = 104;
            }
            if (state.Preferences.SidebarWidth < 120 || state.Preferences.SidebarWidth > 420)
            {
                state.Preferences.SidebarWidth = 158;
            }
            if (state.Preferences.PreviewHeight < 125 || state.Preferences.PreviewHeight > 480)
            {
                state.Preferences.PreviewHeight = 148;
            }
            if (string.IsNullOrEmpty(state.Preferences.SortBy))
            {
                state.Preferences.SortBy = "Name";
            }

            if (state.Tabs.Count == 0)
            {
                string start = GetDefaultStartFolder();
                state.Tabs.Add(new SavedTab
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Title = Path.GetFileName(start),
                    Path = start,
                    FilterKey = "all"
                });
            }

            if (state.ActiveTabIndex < 0 || state.ActiveTabIndex >= state.Tabs.Count)
            {
                state.ActiveTabIndex = 0;
            }
        }

        public static void RecordHistory(ExplorerState state, string fullPath, string actionLabel, DateTime? timestampUtc = null)
        {
            if (state == null || string.IsNullOrWhiteSpace(fullPath))
            {
                return;
            }

            if (state.History == null)
            {
                state.History = new List<HistoryItem>();
            }

            string normalized = NormalizePath(fullPath);
            DateTime when = timestampUtc.HasValue ? timestampUtc.Value.ToUniversalTime() : DateTime.UtcNow;

            HistoryItem existing = state.History.FirstOrDefault(
                h => string.Equals(NormalizePath(h.FullPath), normalized, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                existing.FullPath = normalized;
                existing.FileName = Path.GetFileName(normalized);
                existing.Extension = (Path.GetExtension(normalized) ?? string.Empty).ToLowerInvariant();
                if (!string.IsNullOrEmpty(actionLabel))
                {
                    existing.LastAction = actionLabel;
                }
                existing.LastAccessedUtcIso = when.ToString("o");
                existing.AccessCount = Math.Max(1, existing.AccessCount + 1);
            }
            else
            {
                state.History.Add(new HistoryItem
                {
                    FullPath = normalized,
                    FileName = Path.GetFileName(normalized),
                    Extension = (Path.GetExtension(normalized) ?? string.Empty).ToLowerInvariant(),
                    LastAction = string.IsNullOrEmpty(actionLabel) ? "Aberto" : actionLabel,
                    LastAccessedUtcIso = when.ToString("o"),
                    AccessCount = 1,
                    IsPinned = false
                });
            }

            List<HistoryItem> pinned = state.History.Where(h => h.IsPinned)
                .OrderByDescending(h => h.GetAccessedLocalTime())
                .ToList();

            List<HistoryItem> unpinned = state.History.Where(h => !h.IsPinned)
                .OrderByDescending(h => h.GetAccessedLocalTime())
                .Take(MaxUnpinnedHistory)
                .ToList();

            state.History.Clear();
            state.History.AddRange(pinned);
            state.History.AddRange(unpinned);
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }
            try
            {
                string trimmed = path.Trim();
                string full = Path.GetFullPath(trimmed);
                string root = Path.GetPathRoot(full) ?? string.Empty;
                if (full.Length > root.Length)
                {
                    full = full.TrimEnd('\\', '/');
                }
                return full;
            }
            catch
            {
                return path.Trim();
            }
        }
    }
}
