using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CorelExplorer.Models;
using CorelExplorer.Services;
using CorelExplorer.UI;

namespace CorelExplorer
{
    public sealed class DockerUI : UserControl
    {
        private readonly StateStore _stateStore;
        private readonly FileSystemService _fsService;
        private readonly ThumbnailService _thumbService;
        private readonly CorelBridge _corelBridge;
        private readonly ExplorerState _state;

        private readonly List<ExplorerTab> _tabs = new List<ExplorerTab>();
        private int _activeTabIndex;
        private List<QuickLocation> _windowsQuickAccess = new List<QuickLocation>();

        private List<FileEntry> _rawEntries = new List<FileEntry>();
        private List<FileEntry> _visibleEntries = new List<FileEntry>();
        private readonly List<FileEntry> _selectedEntries = new List<FileEntry>();
        private int _lastAnchorIndex = -1;

        private CancellationTokenSource _browseCts;
        private CancellationTokenSource _filterCts;
        private DispatcherTimer _toastTimer;
        private DispatcherTimer _searchDebounceTimer;
        private DispatcherTimer _zoomDebounceTimer;
        private bool _isEditingPath;
        private bool _suppressFilterComboEvents;
        private bool _suppressSortComboEvents;
        private bool _isDisposed;

        // UI Elements
        private StackPanel _tabStrip;
        private Button _btnBack;
        private Button _btnForward;
        private Button _btnUp;
        private Button _btnStar;
        private Border _breadcrumbContainer;
        private ScrollViewer _breadcrumbScroll;
        private StackPanel _breadcrumbPanel;
        private TextBox _pathTextBox;
        private TextBox _searchBox;
        private TextBlock _searchPlaceholder;
        private Button _btnClearSearch;
        private Button _btnRecursive;

        private StackPanel _filterPillsPanel;
        private ComboBox _dateFilterCombo;
        private ComboBox _sizeFilterCombo;
        private Button _btnClearAllFilters;
        private StackPanel _historyToolbarPanel;

        private ComboBox _sortCombo;
        private Button _btnSortDir;
        private Button _btnGridMode;
        private Button _btnListMode;
        private Slider _zoomSlider;
        private Button _btnPreviewToggle;
        private Button _btnSidebarToggle;

        private ColumnDefinition _sidebarColumn;
        private ColumnDefinition _sidebarSplitterCol;
        private GridSplitter _sidebarSplitter;
        private SidebarPanel _sidebar;

        private RowDefinition _previewRow;
        private RowDefinition _previewSplitterRow;
        private GridSplitter _previewSplitter;
        private PreviewPane _previewPane;
        private QuickLookOverlay _quickLook;

        private VirtualizedBrowserView _browserView;
        private Border _listHeaderBar;
        private Button _hdrNameBtn;
        private Button _hdrTypeBtn;
        private Button _hdrSizeBtn;
        private Button _hdrModifiedBtn;
        private Border _emptyOverlay;
        private TextBlock _emptyText;
        private TextBlock _statusCountText;
        private TextBlock _statusToastText;
        private TextBlock _statusConnectionText;

        public DockerUI()
            : this((Corel.Interop.VGCore.Application)null, null)
        {
        }

        public DockerUI(object app)
            : this(app as Corel.Interop.VGCore.Application, null)
        {
        }

        public DockerUI(Corel.Interop.VGCore.Application app)
            : this(app, null)
        {
        }

        internal DockerUI(Corel.Interop.VGCore.Application app, StateStore customStore)
        {
            _stateStore = customStore ?? new StateStore();
            _fsService = new FileSystemService();
            _thumbService = new ThumbnailService();
            _corelBridge = new CorelBridge(app);
            _state = _stateStore.Load();

            Resources.MergedDictionaries.Add(ThemeResources.DarkResources);
            Background = ThemeResources.BgCanvas;
            Foreground = ThemeResources.TextPrimary;
            FontFamily = new FontFamily("Segoe UI");
            Focusable = true;

            SeedRecentFilesFromCorel();
            RestoreTabsFromState();
            BuildVisualTree();
            HookInternalEvents();

            _sidebar.ApplySectionStates(
                _state.Preferences.SectionFavoritesExpanded,
                _state.Preferences.SectionQuickAccessExpanded,
                _state.Preferences.SectionHistoryExpanded,
                _state.Preferences.SectionDrivesExpanded);

            Loaded += OnControlLoaded;
            Unloaded += OnControlUnloaded;
            PreviewKeyDown += OnDockerPreviewKeyDown;

            RefreshSidebar();
            RenderTabStrip();
            ActivateTab(_activeTabIndex, false);
            RefreshWindowsQuickAccessAsync();
        }

        private void SeedRecentFilesFromCorel()
        {
            if (!_corelBridge.IsConnected)
            {
                return;
            }

            List<string> corelRecents = _corelBridge.GetCorelRecentFiles();
            bool added = false;
            foreach (string path in corelRecents)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                bool existsInHistory = _state.History.Any(
                    h => string.Equals(StateStore.NormalizePath(h.FullPath), StateStore.NormalizePath(path), StringComparison.OrdinalIgnoreCase));
                if (!existsInHistory)
                {
                    StateStore.RecordHistory(_state, path, "Aberto");
                    added = true;
                }
            }
            if (added)
            {
                SaveState();
            }
        }

        private void RestoreTabsFromState()
        {
            _tabs.Clear();
            foreach (SavedTab saved in _state.Tabs)
            {
                string path = saved.Path;
                if (!saved.IsHistoryTab && string.IsNullOrWhiteSpace(path))
                {
                    path = StateStore.GetDefaultStartFolder();
                }

                if (!saved.IsHistoryTab && !IsUncPath(path) && !Directory.Exists(path))
                {
                    path = StateStore.GetDefaultStartFolder();
                }

                ExplorerTab tab = new ExplorerTab
                {
                    Id = string.IsNullOrEmpty(saved.Id) ? Guid.NewGuid().ToString("N") : saved.Id,
                    CurrentPath = path,
                    IsPinned = saved.IsPinned,
                    IsHistoryView = saved.IsHistoryTab,
                    FilterKey = string.IsNullOrEmpty(saved.FilterKey) ? "all" : saved.FilterKey
                };
                tab.UpdateTitleFromPath();
                if (!string.IsNullOrEmpty(saved.Title) && !saved.IsHistoryTab)
                {
                    tab.Title = saved.Title;
                }
                _tabs.Add(tab);
            }

            if (_tabs.Count == 0)
            {
                ExplorerTab def = new ExplorerTab { CurrentPath = StateStore.GetDefaultStartFolder() };
                def.UpdateTitleFromPath();
                _tabs.Add(def);
            }

            _activeTabIndex = Math.Max(0, Math.Min(_state.ActiveTabIndex, _tabs.Count - 1));
        }

        private void BuildVisualTree()
        {
            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Tab bar
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Nav + Breadcrumb
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Search + View Controls
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Filter Strip (Type, Date, Size)
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 4: Workspace
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 5: Status bar

            Border tabBar = BuildTabBar();
            Grid.SetRow(tabBar, 0);
            root.Children.Add(tabBar);

            Border navBar = BuildNavAddressBar();
            Grid.SetRow(navBar, 1);
            root.Children.Add(navBar);

            Border searchViewBar = BuildSearchAndViewBar();
            Grid.SetRow(searchViewBar, 2);
            root.Children.Add(searchViewBar);

            Border filterBar = BuildFilterStrip();
            Grid.SetRow(filterBar, 3);
            root.Children.Add(filterBar);

            Grid workspace = BuildWorkspace();
            Grid.SetRow(workspace, 4);
            root.Children.Add(workspace);

            Border statusBar = BuildStatusBar();
            Grid.SetRow(statusBar, 5);
            root.Children.Add(statusBar);

            Grid shell = new Grid();
            shell.Children.Add(root);

            _quickLook = new QuickLookOverlay(_thumbService);
            _quickLook.StepRequested += StepQuickLook;
            _quickLook.ImportRequested += entry => ExecuteActionOutcome(_corelBridge.ImportFile(entry.FullPath, false), entry.FullPath);
            _quickLook.OpenRequested += entry => ExecuteActionOutcome(_corelBridge.OpenDocument(entry.FullPath), entry.FullPath);
            shell.Children.Add(_quickLook);

            Content = shell;
        }

        private Border BuildTabBar()
        {
            Border bar = new Border
            {
                Background = ThemeResources.BgCanvas,
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(6, 4, 6, 0)
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            ScrollViewer tabScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            tabScroll.PreviewMouseWheel += (s, e) =>
            {
                tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset - (e.Delta / 3.0));
                e.Handled = true;
            };
            _tabStrip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            tabScroll.Content = _tabStrip;
            Grid.SetColumn(tabScroll, 0);
            grid.Children.Add(tabScroll);

            StackPanel rightBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 4)
            };

            Button btnNewTab = new Button
            {
                Content = ThemeResources.CreateIcon(ThemeResources.IconPlus, ThemeResources.TextSecondary, 12),
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Padding = new Thickness(5, 4, 5, 4),
                ToolTip = "Nova aba (Ctrl+T)"
            };
            btnNewTab.Click += (s, e) => AddNewTab(CurrentTab != null && !CurrentTab.IsHistoryView ? CurrentTab.CurrentPath : StateStore.GetDefaultStartFolder());

            Button btnHistoryTab = new Button
            {
                Content = ThemeResources.CreateIcon(ThemeResources.IconHistory, ThemeResources.GoldStar, 13),
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Padding = new Thickness(5, 4, 5, 4),
                Margin = new Thickness(2, 0, 0, 0),
                ToolTip = "Abrir aba de Histórico Completo"
            };
            btnHistoryTab.Click += (s, e) => OpenOrFocusHistoryTab();

            rightBtns.Children.Add(btnNewTab);
            rightBtns.Children.Add(btnHistoryTab);
            Grid.SetColumn(rightBtns, 1);
            grid.Children.Add(rightBtns);

            bar.Child = grid;
            return bar;
        }

        private Border BuildNavAddressBar()
        {
            Border bar = new Border
            {
                Background = ThemeResources.BgHeader,
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(6, 4, 6, 4)
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel navButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 5, 0) };
            _btnSidebarToggle = MakeIconButton(ThemeResources.IconSidebar, "Mostrar/Ocultar barra lateral", () => ToggleSidebar());
            _btnBack = MakeIconButton(ThemeResources.IconBack, "Voltar", () => NavigateBack());
            _btnForward = MakeIconButton(ThemeResources.IconForward, "Avançar", () => NavigateForward());
            _btnUp = MakeIconButton(ThemeResources.IconUp, "Pasta acima (Backspace)", () => NavigateUp());
            Button btnRefresh = MakeIconButton(ThemeResources.IconRefresh, "Atualizar (F5)", () => RefreshCurrentTab());

            navButtons.Children.Add(_btnSidebarToggle);
            navButtons.Children.Add(_btnBack);
            navButtons.Children.Add(_btnForward);
            navButtons.Children.Add(_btnUp);
            navButtons.Children.Add(btnRefresh);
            Grid.SetColumn(navButtons, 0);
            grid.Children.Add(navButtons);

            _breadcrumbContainer = new Border
            {
                Background = ThemeResources.BgCanvas,
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Height = 26,
                Cursor = Cursors.IBeam,
                ClipToBounds = true,
                ToolTip = "Clique para digitar ou colar um caminho (Ctrl+L)"
            };
            _breadcrumbContainer.MouseLeftButtonUp += (s, e) =>
            {
                if (!_isEditingPath && (ReferenceEquals(e.OriginalSource, _breadcrumbContainer) || ReferenceEquals(e.OriginalSource, _breadcrumbPanel) || ReferenceEquals(e.OriginalSource, _breadcrumbScroll)))
                {
                    BeginEditPath();
                }
            };

            Grid pathHost = new Grid();
            _breadcrumbScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(4, 0, 4, 0)
            };
            _breadcrumbPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _breadcrumbScroll.Content = _breadcrumbPanel;

            _pathTextBox = new TextBox
            {
                Background = ThemeResources.BgCanvas,
                Foreground = ThemeResources.TextPrimary,
                CaretBrush = ThemeResources.TextPrimary,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 2, 6, 2),
                FontSize = 11.5,
                VerticalContentAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _pathTextBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    CommitEditPath();
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    EndEditPath();
                }
            };
            _pathTextBox.LostFocus += (s, e) => EndEditPath();

            pathHost.Children.Add(_breadcrumbScroll);
            pathHost.Children.Add(_pathTextBox);
            _breadcrumbContainer.Child = pathHost;
            Grid.SetColumn(_breadcrumbContainer, 1);
            grid.Children.Add(_breadcrumbContainer);

            _btnStar = new Button
            {
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Margin = new Thickness(4, 0, 0, 0),
                Padding = new Thickness(5, 4, 5, 4),
                ToolTip = "Salvar/Remover pasta atual nos Favoritos"
            };
            _btnStar.Click += (s, e) => ToggleCurrentFolderFavorite();
            Grid.SetColumn(_btnStar, 2);
            grid.Children.Add(_btnStar);

            bar.Child = grid;
            return bar;
        }

        private Border BuildSearchAndViewBar()
        {
            Border bar = new Border
            {
                Background = ThemeResources.BgPanel,
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(6, 4, 6, 4)
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border searchBorder = new Border
            {
                Background = ThemeResources.BgCanvas,
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Height = 25,
                MinWidth = 100
            };
            Grid searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            UIElement searchIcon = ThemeResources.CreateIcon(ThemeResources.IconSearch, ThemeResources.TextMuted, 11.5);
            if (searchIcon is FrameworkElement feSearch)
            {
                feSearch.Margin = new Thickness(6, 0, 4, 0);
                feSearch.VerticalAlignment = VerticalAlignment.Center;
            }
            Grid.SetColumn(searchIcon, 0);
            searchGrid.Children.Add(searchIcon);

            Grid boxHost = new Grid();
            _searchPlaceholder = new TextBlock
            {
                Text = "Pesquisar nesta pasta... (Ctrl+F)",
                Foreground = ThemeResources.TextMuted,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0),
                IsHitTestVisible = false
            };
            _searchBox = new TextBox
            {
                Background = Brushes.Transparent,
                Foreground = ThemeResources.TextPrimary,
                CaretBrush = ThemeResources.TextPrimary,
                BorderThickness = new Thickness(0),
                FontSize = 11.5,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(1, 0, 2, 0)
            };
            _searchBox.TextChanged += OnSearchTextChanged;
            boxHost.Children.Add(_searchPlaceholder);
            boxHost.Children.Add(_searchBox);
            Grid.SetColumn(boxHost, 1);
            searchGrid.Children.Add(boxHost);

            _btnClearSearch = new Button
            {
                Content = ThemeResources.CreateIcon(ThemeResources.IconClose, ThemeResources.TextMuted, 9.5),
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Padding = new Thickness(4, 2, 4, 2),
                Visibility = Visibility.Collapsed,
                ToolTip = "Limpar pesquisa (Esc)"
            };
            _btnClearSearch.Click += (s, e) =>
            {
                _searchBox.Text = string.Empty;
                Focus();
            };
            Grid.SetColumn(_btnClearSearch, 2);
            searchGrid.Children.Add(_btnClearSearch);

            _btnRecursive = new Button
            {
                Content = "Sub",
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(5, 2, 5, 2),
                Margin = new Thickness(0, 0, 2, 0),
                ToolTip = "Pesquisar também dentro de subpastas"
            };
            _btnRecursive.Click += (s, e) =>
            {
                _state.Preferences.RecursiveSearch = !_state.Preferences.RecursiveSearch;
                UpdateRecursiveButtonVisual();
                SaveState();
                RefreshCurrentTab();
            };
            Grid.SetColumn(_btnRecursive, 3);
            searchGrid.Children.Add(_btnRecursive);

            searchBorder.Child = searchGrid;
            Grid.SetColumn(searchBorder, 0);
            grid.Children.Add(searchBorder);

            StackPanel right = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };

            _sortCombo = new ComboBox
            {
                Style = (Style)ThemeResources.DarkResources["DarkComboBoxStyle"],
                Width = 96,
                Height = 24,
                Margin = new Thickness(0, 0, 3, 0),
                ToolTip = "Ordenar arquivos e pastas por"
            };
            _sortCombo.Items.Add(new ComboBoxItem { Content = "Nome", Tag = "Name" });
            _sortCombo.Items.Add(new ComboBoxItem { Content = "Última modif.", Tag = "Modified" });
            _sortCombo.Items.Add(new ComboBoxItem { Content = "Tamanho", Tag = "Size" });
            _sortCombo.Items.Add(new ComboBoxItem { Content = "Tipo", Tag = "Type" });
            SelectComboByTag(_sortCombo, _state.Preferences.SortBy);
            _sortCombo.SelectionChanged += (s, e) =>
            {
                if (_suppressSortComboEvents) return;
                ComboBoxItem sel = _sortCombo.SelectedItem as ComboBoxItem;
                if (sel != null && sel.Tag is string sortKey)
                {
                    SetSortBy(sortKey, sortKey == "Name" || sortKey == "Type");
                }
            };
            right.Children.Add(_sortCombo);

            _btnSortDir = new Button
            {
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(4, 2, 4, 2),
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = "Inverter ordem"
            };
            _btnSortDir.Click += (s, e) =>
            {
                _state.Preferences.SortAscending = !_state.Preferences.SortAscending;
                UpdateViewButtonsVisual();
                SaveState();
                ApplyFilterSortAndRenderAsync(false);
            };
            right.Children.Add(_btnSortDir);

            _btnGridMode = new Button
            {
                Content = ThemeResources.CreateIcon(ThemeResources.IconGrid, ThemeResources.TextPrimary, 12.5),
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Padding = new Thickness(4, 3, 4, 3),
                ToolTip = "Grade de Miniaturas"
            };
            _btnGridMode.Click += (s, e) => SetViewMode(true);

            _btnListMode = new Button
            {
                Content = ThemeResources.CreateIcon(ThemeResources.IconList, ThemeResources.TextPrimary, 12.5),
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Padding = new Thickness(4, 3, 4, 3),
                Margin = new Thickness(1, 0, 4, 0),
                ToolTip = "Modo Lista"
            };
            _btnListMode.Click += (s, e) => SetViewMode(false);

            right.Children.Add(_btnGridMode);
            right.Children.Add(_btnListMode);

            _zoomSlider = new Slider
            {
                Style = (Style)ThemeResources.DarkResources["DarkSliderStyle"],
                Minimum = 64,
                Maximum = 220,
                Value = _state.Preferences.ThumbnailSize,
                Width = 56,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = "Tamanho das miniaturas"
            };
            _zoomSlider.ValueChanged += (s, e) =>
            {
                _state.Preferences.ThumbnailSize = Math.Round(_zoomSlider.Value);
                if (_state.Preferences.IsGridView)
                {
                    if (_zoomDebounceTimer == null)
                    {
                        _zoomDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
                        _zoomDebounceTimer.Tick += (s2, e2) =>
                        {
                            _zoomDebounceTimer.Stop();
                            _browserView.SetViewSettings(_state.Preferences.IsGridView, _state.Preferences.ThumbnailSize);
                        };
                    }
                    _zoomDebounceTimer.Stop();
                    _zoomDebounceTimer.Start();
                }
            };
            _zoomSlider.LostMouseCapture += (s, e) => SaveState();
            right.Children.Add(_zoomSlider);

            _btnPreviewToggle = new Button
            {
                Content = ThemeResources.CreateIcon(ThemeResources.IconPreview, ThemeResources.TextPrimary, 13),
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Padding = new Thickness(4, 3, 4, 3),
                ToolTip = "Mostrar/Ocultar painel de Pré-visualização"
            };
            _btnPreviewToggle.Click += (s, e) => TogglePreviewPane();
            right.Children.Add(_btnPreviewToggle);

            Grid.SetColumn(right, 1);
            grid.Children.Add(right);

            bar.Child = grid;
            UpdateRecursiveButtonVisual();
            UpdateViewButtonsVisual();
            return bar;
        }

        private Border BuildFilterStrip()
        {
            Border bar = new Border
            {
                Background = ThemeResources.BgCanvas,
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(6, 3, 6, 3)
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            ScrollViewer filterScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalAlignment = VerticalAlignment.Center
            };
            filterScroll.PreviewMouseWheel += (s, e) =>
            {
                filterScroll.ScrollToHorizontalOffset(filterScroll.HorizontalOffset - (e.Delta / 3.0));
                e.Handled = true;
            };

            Grid filterContainer = new Grid();
            _filterPillsPanel = new StackPanel { Orientation = Orientation.Horizontal };
            _historyToolbarPanel = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
            filterContainer.Children.Add(_filterPillsPanel);
            filterContainer.Children.Add(_historyToolbarPanel);
            filterScroll.Content = filterContainer;
            Grid.SetColumn(filterScroll, 0);
            grid.Children.Add(filterScroll);

            // Date + Size + Clear Filters
            StackPanel advFilters = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };

            _dateFilterCombo = new ComboBox
            {
                Style = (Style)ThemeResources.DarkResources["DarkComboBoxStyle"],
                Width = 108,
                Height = 22,
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = "Filtrar por última modificação (pastas e arquivos)"
            };
            _dateFilterCombo.Items.Add(new ComboBoxItem { Content = "Última modif.", Tag = "all" });
            _dateFilterCombo.Items.Add(new ComboBoxItem { Content = "Última hora", Tag = "1h" });
            _dateFilterCombo.Items.Add(new ComboBoxItem { Content = "Hoje", Tag = "today" });
            _dateFilterCombo.Items.Add(new ComboBoxItem { Content = "Ontem", Tag = "yesterday" });
            _dateFilterCombo.Items.Add(new ComboBoxItem { Content = "Últimos 7 dias", Tag = "7d" });
            _dateFilterCombo.Items.Add(new ComboBoxItem { Content = "Últimos 30 dias", Tag = "30d" });
            _dateFilterCombo.Items.Add(new ComboBoxItem { Content = "Este mês", Tag = "month" });
            _dateFilterCombo.Items.Add(new ComboBoxItem { Content = "Este ano", Tag = "year" });
            _dateFilterCombo.Items.Add(new ComboBoxItem { Content = "Período...", Tag = "custom" });
            _dateFilterCombo.SelectedIndex = 0;
            _dateFilterCombo.SelectionChanged += OnDateFilterChanged;

            _sizeFilterCombo = new ComboBox
            {
                Style = (Style)ThemeResources.DarkResources["DarkComboBoxStyle"],
                Width = 82,
                Height = 22,
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = "Filtrar por tamanho do arquivo"
            };
            _sizeFilterCombo.Items.Add(new ComboBoxItem { Content = "Tamanho", Tag = "all" });
            _sizeFilterCombo.Items.Add(new ComboBoxItem { Content = "< 1 MB", Tag = "small" });
            _sizeFilterCombo.Items.Add(new ComboBoxItem { Content = "1 – 20 MB", Tag = "medium" });
            _sizeFilterCombo.Items.Add(new ComboBoxItem { Content = "> 20 MB", Tag = "large" });
            _sizeFilterCombo.SelectedIndex = 0;
            _sizeFilterCombo.SelectionChanged += OnSizeFilterChanged;

            _btnClearAllFilters = new Button
            {
                Content = "✕ Limpar",
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Foreground = ThemeResources.GoldStar,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(6, 2, 6, 2),
                Visibility = Visibility.Collapsed,
                ToolTip = "Limpar todos os filtros ativos"
            };
            _btnClearAllFilters.Click += (s, e) => ClearAllFiltersForCurrentTab();

            advFilters.Children.Add(_dateFilterCombo);
            advFilters.Children.Add(_sizeFilterCombo);
            advFilters.Children.Add(_btnClearAllFilters);
            Grid.SetColumn(advFilters, 1);
            grid.Children.Add(advFilters);

            bar.Child = grid;
            return bar;
        }

        private Grid BuildWorkspace()
        {
            Grid workspace = new Grid();

            _sidebarColumn = new ColumnDefinition
            {
                Width = _state.Preferences.SidebarVisible
                    ? new GridLength(_state.Preferences.SidebarWidth)
                    : new GridLength(0)
            };
            _sidebarSplitterCol = new ColumnDefinition
            {
                Width = _state.Preferences.SidebarVisible ? new GridLength(4) : new GridLength(0)
            };
            ColumnDefinition mainCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };

            workspace.ColumnDefinitions.Add(_sidebarColumn);
            workspace.ColumnDefinitions.Add(_sidebarSplitterCol);
            workspace.ColumnDefinitions.Add(mainCol);

            _sidebar = new SidebarPanel();
            _sidebar.Visibility = _state.Preferences.SidebarVisible ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumn(_sidebar, 0);
            workspace.Children.Add(_sidebar);

            _sidebarSplitter = new GridSplitter
            {
                Width = 4,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = ThemeResources.BgCanvas,
                Cursor = Cursors.SizeWE,
                Visibility = _state.Preferences.SidebarVisible ? Visibility.Visible : Visibility.Collapsed
            };
            _sidebarSplitter.DragCompleted += (s, e) =>
            {
                if (_sidebarColumn.Width.Value >= 120)
                {
                    _state.Preferences.SidebarWidth = Math.Min(420, _sidebarColumn.Width.Value);
                    SaveState();
                }
            };
            Grid.SetColumn(_sidebarSplitter, 1);
            workspace.Children.Add(_sidebarSplitter);

            Grid rightArea = new Grid();
            rightArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _previewSplitterRow = new RowDefinition
            {
                Height = _state.Preferences.PreviewVisible ? new GridLength(4) : new GridLength(0)
            };
            _previewRow = new RowDefinition
            {
                Height = _state.Preferences.PreviewVisible
                    ? new GridLength(_state.Preferences.PreviewHeight)
                    : new GridLength(0)
            };
            rightArea.RowDefinitions.Add(_previewSplitterRow);
            rightArea.RowDefinitions.Add(_previewRow);

            Grid browserHost = new Grid { Background = ThemeResources.BgCanvas };
            browserHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            browserHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _listHeaderBar = BuildListHeaderBar();
            Grid.SetRow(_listHeaderBar, 0);
            browserHost.Children.Add(_listHeaderBar);

            _browserView = new VirtualizedBrowserView(_thumbService);
            Grid.SetRow(_browserView, 1);
            browserHost.Children.Add(_browserView);

            _emptyOverlay = new Border
            {
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _emptyText = new TextBlock
            {
                Foreground = ThemeResources.TextMuted,
                FontSize = 12.5,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(18)
            };
            _emptyOverlay.Child = _emptyText;
            Grid.SetRow(_emptyOverlay, 1);
            browserHost.Children.Add(_emptyOverlay);

            Grid.SetRow(browserHost, 0);
            rightArea.Children.Add(browserHost);

            _previewSplitter = new GridSplitter
            {
                Height = 4,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = ThemeResources.BgCanvas,
                Cursor = Cursors.SizeNS,
                Visibility = _state.Preferences.PreviewVisible ? Visibility.Visible : Visibility.Collapsed
            };
            _previewSplitter.DragCompleted += (s, e) =>
            {
                if (_previewRow.Height.Value >= 125)
                {
                    _state.Preferences.PreviewHeight = Math.Min(480, _previewRow.Height.Value);
                    SaveState();
                }
            };
            Grid.SetRow(_previewSplitter, 1);
            rightArea.Children.Add(_previewSplitter);

            _previewPane = new PreviewPane(_thumbService);
            _previewPane.Visibility = _state.Preferences.PreviewVisible ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetRow(_previewPane, 2);
            rightArea.Children.Add(_previewPane);

            Grid.SetColumn(rightArea, 2);
            workspace.Children.Add(rightArea);

            return workspace;
        }

        private Border BuildListHeaderBar()
        {
            Border bar = new Border
            {
                Background = ThemeResources.BgPanel,
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 3, 18, 3),
                Visibility = Visibility.Collapsed
            };

            Grid cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });

            _hdrNameBtn = MakeListHeaderButton("Nome", "Name", HorizontalAlignment.Left, new Thickness(5, 0, 0, 0));
            Grid.SetColumn(_hdrNameBtn, 1);
            cols.Children.Add(_hdrNameBtn);

            _hdrTypeBtn = MakeListHeaderButton("Tipo", "Type", HorizontalAlignment.Center, new Thickness(0));
            Grid.SetColumn(_hdrTypeBtn, 2);
            cols.Children.Add(_hdrTypeBtn);

            _hdrSizeBtn = MakeListHeaderButton("Tam.", "Size", HorizontalAlignment.Right, new Thickness(0, 0, 8, 0));
            Grid.SetColumn(_hdrSizeBtn, 3);
            cols.Children.Add(_hdrSizeBtn);

            _hdrModifiedBtn = MakeListHeaderButton("Última mod.", "Modified", HorizontalAlignment.Right, new Thickness(0));
            Grid.SetColumn(_hdrModifiedBtn, 4);
            cols.Children.Add(_hdrModifiedBtn);

            bar.Child = cols;
            return bar;
        }

        private Button MakeListHeaderButton(string label, string sortKey, HorizontalAlignment align, Thickness margin)
        {
            Button btn = new Button
            {
                Content = label,
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                FontSize = 10.5,
                Foreground = ThemeResources.TextSecondary,
                HorizontalAlignment = align,
                Margin = margin,
                Padding = new Thickness(4, 1, 4, 1),
                ToolTip = "Ordenar por " + label
            };
            btn.Click += (s, e) => ToggleSortColumn(sortKey);
            return btn;
        }

        private Border BuildStatusBar()
        {
            Border bar = new Border
            {
                Background = ThemeResources.BgHeader,
                BorderBrush = ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(8, 3.5, 8, 3.5)
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _statusCountText = new TextBlock
            {
                Text = "Pronto",
                Foreground = ThemeResources.TextSecondary,
                FontSize = 10.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_statusCountText, 0);
            grid.Children.Add(_statusCountText);

            _statusToastText = new TextBlock
            {
                Text = string.Empty,
                Foreground = ThemeResources.AccentBlueHover,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(8, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_statusToastText, 1);
            grid.Children.Add(_statusToastText);

            _statusConnectionText = new TextBlock
            {
                Text = _corelBridge.IsConnected ? "● CorelDRAW 2020" : "○ Preview",
                Foreground = _corelBridge.IsConnected ? ThemeResources.SuccessGreen : ThemeResources.TextMuted,
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = _corelBridge.IsConnected
                    ? "Conectado à instância ativa do CorelDRAW 2020"
                    : "Executando fora do CorelDRAW (Preview Standalone)"
            };
            Grid.SetColumn(_statusConnectionText, 2);
            grid.Children.Add(_statusConnectionText);

            bar.Child = grid;
            return bar;
        }

        private void HookInternalEvents()
        {
            _browserView.ContextMenuFactory = entry =>
            {
                bool isHistory = CurrentTab != null && CurrentTab.IsHistoryView;
                return BuildEntryContextMenu(entry, isHistory);
            };
            _browserView.ItemClicked += OnEntryClicked;
            _browserView.ItemDoubleClicked += entry => ActivateEntry(entry);
            _browserView.ItemDragStarted += OnEntryDragStarted;
            _browserView.EmptyAreaClicked += () => ClearSelection();

            _fsService.FolderChanged += () =>
            {
                if (_isDisposed) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (CurrentTab != null && !CurrentTab.IsHistoryView && !_isEditingPath)
                    {
                        LoadTabContent(CurrentTab, false);
                    }
                }));
            };

            _corelBridge.FileActivityObserved += (filePath, actionLabel) =>
            {
                if (_isDisposed) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    StateStore.RecordHistory(_state, filePath, actionLabel);
                    SaveState();
                    _sidebar.RenderHistory(_state.History);
                    if (CurrentTab != null && CurrentTab.IsHistoryView)
                    {
                        LoadTabContent(CurrentTab, false);
                    }
                }));
            };

            _sidebar.NavigateRequested += (path, newTab) =>
            {
                if (newTab) AddNewTab(path);
                else NavigateCurrentTab(path, true);
            };
            _sidebar.AddFavoriteFolderRequested += path => AddFavoriteFolder(path);
            _sidebar.AddCustomFavoriteRequested += (path, customName) => AddFavoriteFolder(path, customName);
            _sidebar.RemoveFavoriteRequested += fav => RemoveFavoriteFolder(fav);
            _sidebar.RenameFavoriteRequested += (fav, newName) =>
            {
                fav.Name = newName;
                SaveState();
                RefreshSidebar();
                ShowToast("Favorito renomeado.");
            };
            _sidebar.MoveFavoriteRequested += (fav, delta) => MoveFavorite(fav, delta);
            _sidebar.RefreshQuickAccessRequested += () => RefreshWindowsQuickAccessAsync();
            _sidebar.SectionExpandedChanged += (key, expanded) =>
            {
                if (key == "favorites") _state.Preferences.SectionFavoritesExpanded = expanded;
                else if (key == "quickaccess") _state.Preferences.SectionQuickAccessExpanded = expanded;
                else if (key == "history") _state.Preferences.SectionHistoryExpanded = expanded;
                else if (key == "drives") _state.Preferences.SectionDrivesExpanded = expanded;
                SaveState();
            };

            _sidebar.OpenFullHistoryTabRequested += () => OpenOrFocusHistoryTab();
            _sidebar.HistoryPreviewRequested += item =>
            {
                FileEntry entry = FileSystemService.CreateEntryFromPath(item.FullPath);
                if (entry != null)
                {
                    entry.HistoryAction = item.LastAction;
                    entry.HistoryTimestamp = item.GetAccessedLocalTime();
                    entry.IsHistoryPinned = item.IsPinned;
                    _previewPane.ShowEntry(entry);
                }
            };
            _sidebar.HistoryActivateRequested += item =>
            {
                ExecuteActionOutcome(_corelBridge.SmartActivateFile(item.FullPath), item.FullPath);
            };
            _sidebar.HistoryImportRequested += item =>
            {
                ExecuteActionOutcome(_corelBridge.ImportFile(item.FullPath, false), item.FullPath);
            };
            _sidebar.HistoryTogglePinRequested += item =>
            {
                item.IsPinned = !item.IsPinned;
                SaveState();
                RefreshSidebar();
                if (CurrentTab != null && CurrentTab.IsHistoryView) LoadTabContent(CurrentTab, false);
            };
            _sidebar.HistoryRemoveRequested += item =>
            {
                _state.History.Remove(item);
                SaveState();
                RefreshSidebar();
                if (CurrentTab != null && CurrentTab.IsHistoryView) LoadTabContent(CurrentTab, false);
            };

            _previewPane.ImportRequested += entry => ExecuteActionOutcome(_corelBridge.ImportFile(entry.FullPath, false), entry.FullPath);
            _previewPane.ImportCenteredRequested += entry => ExecuteActionOutcome(_corelBridge.ImportFile(entry.FullPath, true), entry.FullPath);
            _previewPane.OpenRequested += entry => ExecuteActionOutcome(_corelBridge.OpenDocument(entry.FullPath), entry.FullPath);
            _previewPane.ExpandQuickLookRequested += entry => OpenQuickLook(entry);
        }

        private ExplorerTab CurrentTab
        {
            get
            {
                if (_activeTabIndex >= 0 && _activeTabIndex < _tabs.Count)
                {
                    return _tabs[_activeTabIndex];
                }
                return null;
            }
        }

        private void OnControlLoaded(object sender, RoutedEventArgs e)
        {
            _sidebar.RefreshDrives();
            RefreshWindowsQuickAccessAsync();
        }

        private void OnControlUnloaded(object sender, RoutedEventArgs e)
        {
            SaveState();
        }

        private void RefreshWindowsQuickAccessAsync()
        {
            FileSystemService.GetWindowsQuickAccessFoldersAsync().ContinueWith(t =>
            {
                if (_isDisposed || t.Status != TaskStatus.RanToCompletion) return;
                List<QuickLocation> items = t.Result ?? new List<QuickLocation>();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_isDisposed) return;
                    _windowsQuickAccess = items;
                    string activePath = CurrentTab != null && !CurrentTab.IsHistoryView ? CurrentTab.CurrentPath : string.Empty;
                    _sidebar.RenderWindowsQuickAccess(_windowsQuickAccess, activePath);
                }));
            });
        }

        private void OnDockerPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBox)
            {
                if (e.Key == Key.Escape && ReferenceEquals(Keyboard.FocusedElement, _searchBox))
                {
                    _searchBox.Text = string.Empty;
                    Focus();
                    e.Handled = true;
                }
                return;
            }

            if (_quickLook.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape || e.Key == Key.Space)
                {
                    _quickLook.Close();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Left || e.Key == Key.Up)
                {
                    StepQuickLook(-1);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Right || e.Key == Key.Down)
                {
                    StepQuickLook(1);
                    e.Handled = true;
                    return;
                }
            }

            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                if (e.Key == Key.T)
                {
                    AddNewTab(CurrentTab != null && !CurrentTab.IsHistoryView ? CurrentTab.CurrentPath : StateStore.GetDefaultStartFolder());
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.W)
                {
                    if (CurrentTab != null && !CurrentTab.IsPinned && _tabs.Count > 1)
                    {
                        CloseTab(_activeTabIndex);
                    }
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.F)
                {
                    _searchBox.Focus();
                    _searchBox.SelectAll();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.L)
                {
                    BeginEditPath();
                    e.Handled = true;
                    return;
                }
            }

            if (e.Key == Key.Escape && CurrentTab != null && !string.IsNullOrEmpty(CurrentTab.SearchQuery))
            {
                ClearSearchUiAndQuery(CurrentTab);
                ApplyFilterSortAndRenderAsync(true);
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                RefreshCurrentTab();
                e.Handled = true;
            }
            else if (e.Key == Key.Back)
            {
                NavigateUp();
                e.Handled = true;
            }
            else if (e.Key == Key.Space)
            {
                FileEntry primary = _selectedEntries.FirstOrDefault(x => !x.IsDirectory);
                if (primary != null)
                {
                    OpenQuickLook(primary);
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Enter)
            {
                FileEntry primary = _selectedEntries.FirstOrDefault();
                if (primary != null)
                {
                    ActivateEntry(primary);
                    e.Handled = true;
                }
            }
        }

        // ==================== TAB MANAGEMENT ====================

        private void RenderTabStrip()
        {
            _tabStrip.Children.Clear();
            for (int i = 0; i < _tabs.Count; i++)
            {
                int index = i;
                ExplorerTab tab = _tabs[i];
                bool isActive = index == _activeTabIndex;
                bool isUnc = !tab.IsHistoryView && IsUncPath(tab.CurrentPath);

                Border tabBorder = new Border
                {
                    Background = isActive ? ThemeResources.BgHeader : ThemeResources.BgPanel,
                    BorderBrush = ThemeResources.BorderSubtle,
                    BorderThickness = isActive ? new Thickness(1, 1, 1, 0) : new Thickness(1, 1, 1, 1),
                    CornerRadius = new CornerRadius(5, 5, 0, 0),
                    Margin = new Thickness(0, 0, 3, 0),
                    Cursor = Cursors.Hand,
                    MaxWidth = 165,
                    ToolTip = tab.IsHistoryView ? "Histórico completo de arquivos" : tab.CurrentPath
                };

                Grid inner = new Grid();
                inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2) });
                inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Border accent = new Border
                {
                    Height = 2,
                    Background = isActive ? ThemeResources.AccentBlue : Brushes.Transparent,
                    CornerRadius = new CornerRadius(5, 5, 0, 0)
                };
                Grid.SetRow(accent, 0);
                inner.Children.Add(accent);

                StackPanel content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(7, 4, 5, 4)
                };

                if (tab.IsPinned)
                {
                    UIElement pin = ThemeResources.CreateIcon(ThemeResources.IconPin, ThemeResources.GoldStar, 9.5);
                    if (pin is FrameworkElement fePin)
                    {
                        fePin.Margin = new Thickness(0, 0, 4, 0);
                        fePin.VerticalAlignment = VerticalAlignment.Center;
                    }
                    content.Children.Add(pin);
                }

                string iconPath = tab.IsHistoryView
                    ? ThemeResources.IconHistory
                    : (isUnc ? ThemeResources.IconNetwork : ThemeResources.IconFolder);
                Brush iconBrush = tab.IsHistoryView
                    ? ThemeResources.GoldStar
                    : (isUnc ? ThemeResources.SuccessGreen : (isActive ? ThemeResources.AccentBlue : ThemeResources.TextMuted));

                UIElement tabIcon = ThemeResources.CreateIcon(iconPath, iconBrush, 11.5);
                if (tabIcon is FrameworkElement feIcon)
                {
                    feIcon.Margin = new Thickness(0, 0, 5, 0);
                    feIcon.VerticalAlignment = VerticalAlignment.Center;
                }
                content.Children.Add(tabIcon);

                TextBlock title = new TextBlock
                {
                    Text = tab.Title,
                    Foreground = isActive ? ThemeResources.TextPrimary : ThemeResources.TextSecondary,
                    FontSize = 11,
                    FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 100,
                    VerticalAlignment = VerticalAlignment.Center
                };
                content.Children.Add(title);

                if (!tab.IsPinned && _tabs.Count > 1)
                {
                    Button closeBtn = new Button
                    {
                        Content = ThemeResources.CreateIcon(ThemeResources.IconClose, ThemeResources.TextMuted, 8.5),
                        Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                        Padding = new Thickness(3, 2, 3, 2),
                        Margin = new Thickness(4, 0, 0, 0),
                        ToolTip = "Fechar aba (Ctrl+W)"
                    };
                    closeBtn.Click += (s, e) =>
                    {
                        e.Handled = true;
                        CloseTab(index);
                    };
                    content.Children.Add(closeBtn);
                }

                Grid.SetRow(content, 1);
                inner.Children.Add(content);
                tabBorder.Child = inner;

                tabBorder.MouseLeftButtonUp += (s, e) => ActivateTab(index, true);
                tabBorder.MouseDown += (s, e) =>
                {
                    if (e.ChangedButton == MouseButton.Middle && !tab.IsPinned && _tabs.Count > 1)
                    {
                        e.Handled = true;
                        CloseTab(index);
                    }
                };

                ContextMenu tabMenu = new ContextMenu();
                AddMenuItem(tabMenu, "Nova aba", () => AddNewTab(tab.IsHistoryView ? StateStore.GetDefaultStartFolder() : tab.CurrentPath));
                if (!tab.IsHistoryView)
                {
                    AddMenuItem(tabMenu, "Duplicar aba", () => AddNewTab(tab.CurrentPath));
                }
                AddMenuItem(tabMenu, tab.IsPinned ? "Desafixar aba" : "Fixar aba", () =>
                {
                    tab.IsPinned = !tab.IsPinned;
                    SaveState();
                    RenderTabStrip();
                });
                tabMenu.Items.Add(new Separator());
                if (!tab.IsPinned && _tabs.Count > 1)
                {
                    AddMenuItem(tabMenu, "Fechar aba", () => CloseTab(index));
                }
                if (_tabs.Count > 1)
                {
                    AddMenuItem(tabMenu, "Fechar outras abas", () => CloseOtherTabs(index));
                }
                tabBorder.ContextMenu = tabMenu;

                _tabStrip.Children.Add(tabBorder);
            }
        }

        public void AddNewTab(string path)
        {
            string target = StateStore.NormalizePath(path);
            if (string.IsNullOrWhiteSpace(target) || (!IsUncPath(target) && !Directory.Exists(target)))
            {
                target = StateStore.GetDefaultStartFolder();
            }

            ExplorerTab tab = new ExplorerTab
            {
                CurrentPath = target,
                FilterKey = "all"
            };
            tab.UpdateTitleFromPath();
            _tabs.Add(tab);
            ActivateTab(_tabs.Count - 1, true);
        }

        public void OpenOrFocusHistoryTab()
        {
            int existing = _tabs.FindIndex(t => t.IsHistoryView);
            if (existing >= 0)
            {
                ActivateTab(existing, true);
                return;
            }

            ExplorerTab histTab = new ExplorerTab
            {
                IsHistoryView = true,
                FilterKey = "all",
                HistoryFilterKey = "all"
            };
            histTab.UpdateTitleFromPath();
            _tabs.Add(histTab);
            ActivateTab(_tabs.Count - 1, true);
        }

        private void CloseTab(int index)
        {
            if (_tabs.Count <= 1 || index < 0 || index >= _tabs.Count) return;
            if (_tabs[index].IsPinned) return;

            _tabs.RemoveAt(index);
            if (_activeTabIndex >= _tabs.Count)
            {
                _activeTabIndex = _tabs.Count - 1;
            }
            else if (index < _activeTabIndex)
            {
                _activeTabIndex--;
            }

            ActivateTab(_activeTabIndex, true);
        }

        private void CloseOtherTabs(int keepIndex)
        {
            ExplorerTab keep = _tabs[keepIndex];
            for (int i = _tabs.Count - 1; i >= 0; i--)
            {
                if (i != keepIndex && !_tabs[i].IsPinned)
                {
                    _tabs.RemoveAt(i);
                }
            }
            _activeTabIndex = Math.Max(0, _tabs.IndexOf(keep));
            ActivateTab(_activeTabIndex, true);
        }

        private void ActivateTab(int index, bool saveState)
        {
            if (index < 0 || index >= _tabs.Count) return;
            _activeTabIndex = index;
            ExplorerTab tab = _tabs[_activeTabIndex];

            SyncSearchBoxFromTab(tab);
            SyncFilterCombosFromTab(tab);

            RenderTabStrip();
            RenderFilterPills();
            UpdateNavigationUi();
            LoadTabContent(tab, true);

            if (saveState)
            {
                SaveState();
            }
        }

        private void SyncSearchBoxFromTab(ExplorerTab tab)
        {
            if (_searchDebounceTimer != null) _searchDebounceTimer.Stop();
            _searchBox.TextChanged -= OnSearchTextChanged;
            _searchBox.Text = tab != null ? (tab.SearchQuery ?? string.Empty) : string.Empty;
            _searchPlaceholder.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            _btnClearSearch.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Collapsed : Visibility.Visible;
            _searchBox.TextChanged += OnSearchTextChanged;
        }

        private void ClearSearchUiAndQuery(ExplorerTab tab)
        {
            if (tab != null)
            {
                tab.SearchQuery = string.Empty;
            }
            SyncSearchBoxFromTab(tab);
        }

        private void SyncFilterCombosFromTab(ExplorerTab tab)
        {
            _suppressFilterComboEvents = true;
            try
            {
                bool isHist = tab == null || tab.IsHistoryView;
                _dateFilterCombo.Visibility = isHist ? Visibility.Collapsed : Visibility.Visible;
                _sizeFilterCombo.Visibility = isHist ? Visibility.Collapsed : Visibility.Visible;

                if (tab != null)
                {
                    SelectComboByTag(_dateFilterCombo, tab.DateFilterKey);
                    SelectComboByTag(_sizeFilterCombo, tab.SizeFilterKey);
                    _btnClearAllFilters.Visibility = tab.HasActiveFilters() ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            finally
            {
                _suppressFilterComboEvents = false;
            }
            UpdateViewButtonsVisual();
        }

        // ==================== NAVIGATION & BREADCRUMB ====================

        public void NavigateCurrentTab(string path, bool recordHistory)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                ShowToast("Caminho inválido.");
                return;
            }

            string normTarget = StateStore.NormalizePath(path);
            if (!IsUncPath(normTarget) && !Directory.Exists(normTarget))
            {
                ShowToast("Pasta não encontrada: " + normTarget);
                return;
            }

            ExplorerTab tab = CurrentTab;
            if (tab == null) return;

            bool sameFolder = !tab.IsHistoryView &&
                              string.Equals(StateStore.NormalizePath(tab.CurrentPath), normTarget, StringComparison.OrdinalIgnoreCase);

            // Windows Explorer behavior: entering any folder clears active search query so folder contents appear intact!
            ClearSearchUiAndQuery(tab);

            if (sameFolder)
            {
                SyncFilterCombosFromTab(tab);
                RefreshCurrentTab();
                return;
            }

            if (recordHistory && !tab.IsHistoryView && !string.IsNullOrEmpty(tab.CurrentPath))
            {
                tab.BackStack.Push(tab.CurrentPath);
                tab.ForwardStack.Clear();
            }

            tab.IsHistoryView = false;
            tab.CurrentPath = normTarget;
            tab.UpdateTitleFromPath();

            SyncFilterCombosFromTab(tab);
            RenderTabStrip();
            RenderFilterPills();
            UpdateNavigationUi();
            LoadTabContent(tab, true);
            SaveState();
        }

        private void NavigateBack()
        {
            ExplorerTab tab = CurrentTab;
            if (tab == null || tab.IsHistoryView || tab.BackStack.Count == 0) return;

            string prev = tab.BackStack.Pop();
            if (!IsUncPath(prev) && !Directory.Exists(prev)) return;

            ClearSearchUiAndQuery(tab);
            tab.ForwardStack.Push(tab.CurrentPath);
            tab.CurrentPath = prev;
            tab.UpdateTitleFromPath();
            SyncFilterCombosFromTab(tab);
            RenderTabStrip();
            UpdateNavigationUi();
            LoadTabContent(tab, true);
            SaveState();
        }

        private void NavigateForward()
        {
            ExplorerTab tab = CurrentTab;
            if (tab == null || tab.IsHistoryView || tab.ForwardStack.Count == 0) return;

            string next = tab.ForwardStack.Pop();
            if (!IsUncPath(next) && !Directory.Exists(next)) return;

            ClearSearchUiAndQuery(tab);
            tab.BackStack.Push(tab.CurrentPath);
            tab.CurrentPath = next;
            tab.UpdateTitleFromPath();
            SyncFilterCombosFromTab(tab);
            RenderTabStrip();
            UpdateNavigationUi();
            LoadTabContent(tab, true);
            SaveState();
        }

        private void NavigateUp()
        {
            ExplorerTab tab = CurrentTab;
            if (tab == null || tab.IsHistoryView || string.IsNullOrEmpty(tab.CurrentPath)) return;

            try
            {
                DirectoryInfo parent = Directory.GetParent(tab.CurrentPath);
                if (parent != null)
                {
                    NavigateCurrentTab(parent.FullName, true);
                }
            }
            catch
            {
                // Root reached
            }
        }

        private void RefreshCurrentTab()
        {
            if (CurrentTab != null)
            {
                LoadTabContent(CurrentTab, true);
            }
        }

        private void UpdateNavigationUi()
        {
            ExplorerTab tab = CurrentTab;
            bool isHist = tab == null || tab.IsHistoryView;

            _btnBack.IsEnabled = !isHist && tab.BackStack.Count > 0;
            _btnForward.IsEnabled = !isHist && tab.ForwardStack.Count > 0;

            bool hasParent = false;
            if (!isHist && !string.IsNullOrEmpty(tab.CurrentPath))
            {
                try { hasParent = Directory.GetParent(tab.CurrentPath) != null; } catch { }
            }
            _btnUp.IsEnabled = hasParent;
            _btnStar.IsEnabled = !isHist;
            _btnRecursive.IsEnabled = !isHist;

            UpdateFavoriteStarButton();
            RenderBreadcrumbs();
            string activePath = isHist ? string.Empty : tab.CurrentPath;
            _sidebar.RenderFavorites(_state.Favorites, activePath);
            _sidebar.RenderWindowsQuickAccess(_windowsQuickAccess, activePath);
        }

        private void RenderBreadcrumbs()
        {
            _breadcrumbPanel.Children.Clear();
            ExplorerTab tab = CurrentTab;
            if (tab == null) return;

            if (tab.IsHistoryView)
            {
                _breadcrumbPanel.Children.Add(new TextBlock
                {
                    Text = "Histórico de Arquivos (Abertos, Importados e Salvos)",
                    Foreground = ThemeResources.GoldStar,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(4, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                return;
            }

            string path = tab.CurrentPath ?? string.Empty;
            if (string.IsNullOrEmpty(path)) return;

            if (IsUncPath(path))
            {
                UIElement netIcon = ThemeResources.CreateIcon(ThemeResources.IconNetwork, ThemeResources.SuccessGreen, 11);
                if (netIcon is FrameworkElement feNet)
                {
                    feNet.Margin = new Thickness(3, 0, 3, 0);
                    feNet.VerticalAlignment = VerticalAlignment.Center;
                }
                _breadcrumbPanel.Children.Add(netIcon);
            }

            List<Tuple<string, string>> segments = SplitPathSegments(path);
            for (int i = 0; i < segments.Count; i++)
            {
                if (i > 0)
                {
                    _breadcrumbPanel.Children.Add(new TextBlock
                    {
                        Text = "›",
                        Foreground = ThemeResources.TextMuted,
                        FontSize = 12,
                        Margin = new Thickness(1, 0, 1, 1),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }

                string label = segments[i].Item1;
                string full = segments[i].Item2;
                bool isLast = i == segments.Count - 1;

                Button segBtn = new Button
                {
                    Content = label,
                    Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                    Foreground = isLast ? ThemeResources.TextPrimary : ThemeResources.TextSecondary,
                    FontWeight = isLast ? FontWeights.SemiBold : FontWeights.Normal,
                    FontSize = 11,
                    Padding = new Thickness(4, 2, 4, 2),
                    ToolTip = full
                };
                segBtn.Click += (s, e) => NavigateCurrentTab(full, true);
                _breadcrumbPanel.Children.Add(segBtn);
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _breadcrumbScroll.ScrollToRightEnd();
            }), DispatcherPriority.Loaded);
        }

        public static List<Tuple<string, string>> SplitPathSegments(string path)
        {
            List<Tuple<string, string>> list = new List<Tuple<string, string>>();
            if (string.IsNullOrWhiteSpace(path)) return list;

            try
            {
                if (IsUncPath(path))
                {
                    string stripped = path.TrimStart('\\');
                    string[] parts = stripped.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2)
                    {
                        string shareRoot = "\\\\" + parts[0] + "\\" + parts[1];
                        list.Add(Tuple.Create(parts[0] + "\\" + parts[1], shareRoot));
                        string acc = shareRoot;
                        for (int i = 2; i < parts.Length; i++)
                        {
                            acc = acc + "\\" + parts[i];
                            list.Add(Tuple.Create(parts[i], acc));
                        }
                        return list;
                    }
                    list.Add(Tuple.Create(path, path));
                    return list;
                }

                string root = Path.GetPathRoot(path);
                if (!string.IsNullOrEmpty(root))
                {
                    list.Add(Tuple.Create(root.TrimEnd('\\'), root));
                    string rest = path.Substring(root.Length).Trim('\\', '/');
                    if (!string.IsNullOrEmpty(rest))
                    {
                        string acc = root.TrimEnd('\\');
                        foreach (string part in rest.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            acc = acc + "\\" + part;
                            list.Add(Tuple.Create(part, acc));
                        }
                    }
                }
                else
                {
                    list.Add(Tuple.Create(path, path));
                }
            }
            catch
            {
                list.Add(Tuple.Create(path, path));
            }
            return list;
        }

        private static bool IsUncPath(string path)
        {
            return !string.IsNullOrWhiteSpace(path) && path.StartsWith(@"\\");
        }

        private void BeginEditPath()
        {
            ExplorerTab tab = CurrentTab;
            if (tab == null || tab.IsHistoryView) return;

            _isEditingPath = true;
            _breadcrumbScroll.Visibility = Visibility.Collapsed;
            _pathTextBox.Text = tab.CurrentPath;
            _pathTextBox.Visibility = Visibility.Visible;
            _pathTextBox.Focus();
            _pathTextBox.SelectAll();
        }

        private void CommitEditPath()
        {
            string entered = (_pathTextBox.Text ?? string.Empty).Trim();
            EndEditPath();
            if (!string.IsNullOrEmpty(entered))
            {
                if (IsUncPath(entered) || Directory.Exists(entered))
                {
                    NavigateCurrentTab(entered, true);
                }
                else if (File.Exists(entered))
                {
                    string dir = Path.GetDirectoryName(entered);
                    if (!string.IsNullOrEmpty(dir)) NavigateCurrentTab(dir, true);
                }
                else
                {
                    ShowToast("Caminho inválido ou inacessível.");
                }
            }
        }

        private void EndEditPath()
        {
            _isEditingPath = false;
            _pathTextBox.Visibility = Visibility.Collapsed;
            _breadcrumbScroll.Visibility = Visibility.Visible;
        }

        // ==================== FAVORITES ====================

        private void UpdateFavoriteStarButton()
        {
            ExplorerTab tab = CurrentTab;
            bool isFav = tab != null && !tab.IsHistoryView && IsPathFavorite(tab.CurrentPath);
            _btnStar.Content = ThemeResources.CreateIcon(
                isFav ? ThemeResources.IconStarFilled : ThemeResources.IconStarOutline,
                isFav ? ThemeResources.GoldStar : ThemeResources.TextSecondary,
                13.5);
            _btnStar.ToolTip = isFav ? "Remover pasta dos Favoritos" : "Adicionar pasta aos Favoritos";
        }

        private bool IsPathFavorite(string path)
        {
            string norm = StateStore.NormalizePath(path);
            return _state.Favorites.Any(f => string.Equals(StateStore.NormalizePath(f.Path), norm, StringComparison.OrdinalIgnoreCase));
        }

        private void ToggleCurrentFolderFavorite()
        {
            ExplorerTab tab = CurrentTab;
            if (tab == null || tab.IsHistoryView || string.IsNullOrWhiteSpace(tab.CurrentPath)) return;

            string norm = StateStore.NormalizePath(tab.CurrentPath);
            FavoriteFolder existing = _state.Favorites.FirstOrDefault(
                f => string.Equals(StateStore.NormalizePath(f.Path), norm, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                _state.Favorites.Remove(existing);
                ShowToast("Removido dos Favoritos: " + existing.Name);
            }
            else
            {
                AddFavoriteFolderInternal(norm, null);
            }

            SaveState();
            UpdateFavoriteStarButton();
            RefreshSidebar();
        }

        public void AddFavoriteFolder(string folderPath, string customName = null)
        {
            if (AddFavoriteFolderInternal(folderPath, customName))
            {
                SaveState();
                UpdateFavoriteStarButton();
                RefreshSidebar();
            }
        }

        private bool AddFavoriteFolderInternal(string folderPath, string customName)
        {
            if (string.IsNullOrWhiteSpace(folderPath)) return false;

            string norm = StateStore.NormalizePath(folderPath);
            if (!IsUncPath(norm) && !Directory.Exists(norm))
            {
                ShowToast("Pasta local não encontrada.");
                return false;
            }

            if (IsPathFavorite(norm))
            {
                ShowToast("Esta pasta já está nos Favoritos.");
                return false;
            }

            string name = !string.IsNullOrWhiteSpace(customName)
                ? customName.Trim()
                : Path.GetFileName(norm.TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(name)) name = norm;

            string[] palette = new[] { "#2D8CEB", "#10B981", "#F59E0B", "#EC4899", "#8B5CF6", "#14B8A6" };
            string color = palette[_state.Favorites.Count % palette.Length];

            _state.Favorites.Add(new FavoriteFolder
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Path = norm,
                ColorHex = color
            });
            ShowToast("Salvo nos Favoritos: " + name);
            return true;
        }

        private void RemoveFavoriteFolder(FavoriteFolder fav)
        {
            if (fav == null) return;
            _state.Favorites.Remove(fav);
            SaveState();
            UpdateFavoriteStarButton();
            RefreshSidebar();
            ShowToast("Favorito removido.");
        }

        private void MoveFavorite(FavoriteFolder fav, int delta)
        {
            int idx = _state.Favorites.IndexOf(fav);
            if (idx < 0) return;
            int next = idx + delta;
            if (next < 0 || next >= _state.Favorites.Count) return;

            _state.Favorites.RemoveAt(idx);
            _state.Favorites.Insert(next, fav);
            SaveState();
            RefreshSidebar();
        }

        private void RefreshSidebar()
        {
            string activePath = CurrentTab != null && !CurrentTab.IsHistoryView ? CurrentTab.CurrentPath : string.Empty;
            _sidebar.RenderFavorites(_state.Favorites, activePath);
            _sidebar.RenderHistory(_state.History);
            _sidebar.RenderWindowsQuickAccess(_windowsQuickAccess, activePath);
        }

        // ==================== FILTERS, DATE RANGE, SORT & ASYNC CONTENT ====================

        private void RenderFilterPills()
        {
            ExplorerTab tab = CurrentTab;
            if (tab == null) return;

            if (tab.IsHistoryView)
            {
                _filterPillsPanel.Visibility = Visibility.Collapsed;
                _historyToolbarPanel.Visibility = Visibility.Visible;
                _historyToolbarPanel.Children.Clear();

                AddFilterPill(_historyToolbarPanel, "Todos", "all", tab.HistoryFilterKey, true);
                AddFilterPill(_historyToolbarPanel, "Abertos", "Aberto", tab.HistoryFilterKey, true);
                AddFilterPill(_historyToolbarPanel, "Importados", "Importado", tab.HistoryFilterKey, true);
                AddFilterPill(_historyToolbarPanel, "Salvos", "Salvo", tab.HistoryFilterKey, true);
                AddFilterPill(_historyToolbarPanel, "Fixados ★", "pinned", tab.HistoryFilterKey, true);

                Button clearBtn = new Button
                {
                    Content = "Limpar não fixados",
                    Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"],
                    Padding = new Thickness(7, 2, 7, 2),
                    FontSize = 10.5,
                    Margin = new Thickness(6, 0, 0, 0)
                };
                clearBtn.Click += (s, e) =>
                {
                    _state.History.RemoveAll(h => !h.IsPinned);
                    SaveState();
                    RefreshSidebar();
                    LoadTabContent(tab, false);
                    ShowToast("Histórico não fixado limpo.");
                };
                _historyToolbarPanel.Children.Add(clearBtn);
            }
            else
            {
                _historyToolbarPanel.Visibility = Visibility.Collapsed;
                _filterPillsPanel.Visibility = Visibility.Visible;
                _filterPillsPanel.Children.Clear();

                AddFilterPill(_filterPillsPanel, "Todos", "all", tab.FilterKey, false);
                AddFilterPill(_filterPillsPanel, "Gráficos", "graphics", tab.FilterKey, false);
                AddFilterPill(_filterPillsPanel, "CDR", "cdr", tab.FilterKey, false);
                AddFilterPill(_filterPillsPanel, "Imagens", "images", tab.FilterKey, false);
                AddFilterPill(_filterPillsPanel, "Vetores", "vectors", tab.FilterKey, false);
                AddFilterPill(_filterPillsPanel, "PDF/AI", "docs", tab.FilterKey, false);
                AddFilterPill(_filterPillsPanel, "Pastas", "folders", tab.FilterKey, false);
                AddFilterPill(_filterPillsPanel, "Arquivos", "files", tab.FilterKey, false);
            }
        }

        private void AddFilterPill(StackPanel container, string label, string key, string activeKey, bool isHistoryPill)
        {
            bool active = string.Equals(key, activeKey, StringComparison.OrdinalIgnoreCase);
            Button btn = new Button
            {
                Content = label,
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Background = active ? ThemeResources.AccentBlue : ThemeResources.BgCard,
                Foreground = active ? Brushes.White : ThemeResources.TextSecondary,
                BorderBrush = active ? ThemeResources.AccentBlue : ThemeResources.BorderSubtle,
                BorderThickness = new Thickness(1),
                FontSize = 10.5,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 4, 0)
            };
            btn.Click += (s, e) =>
            {
                ExplorerTab tab = CurrentTab;
                if (tab == null) return;
                if (isHistoryPill) tab.HistoryFilterKey = key;
                else tab.FilterKey = key;
                SaveState();
                RenderFilterPills();
                SyncFilterCombosFromTab(tab);
                ApplyFilterSortAndRenderAsync(true);
            };
            container.Children.Add(btn);
        }

        private void OnDateFilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressFilterComboEvents || CurrentTab == null) return;
            ComboBoxItem sel = _dateFilterCombo.SelectedItem as ComboBoxItem;
            if (sel == null || !(sel.Tag is string key)) return;

            if (key == "custom")
            {
                DateTime? fromDate;
                DateTime? toDate;
                if (!PromptCustomDateRange(CurrentTab.CustomDateFrom, CurrentTab.CustomDateTo, out fromDate, out toDate))
                {
                    SyncFilterCombosFromTab(CurrentTab);
                    return;
                }
                CurrentTab.CustomDateFrom = fromDate;
                CurrentTab.CustomDateTo = toDate;
            }

            CurrentTab.DateFilterKey = key;
            SyncFilterCombosFromTab(CurrentTab);
            ApplyFilterSortAndRenderAsync(true);
        }

        private void OnSizeFilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressFilterComboEvents || CurrentTab == null) return;
            ComboBoxItem sel = _sizeFilterCombo.SelectedItem as ComboBoxItem;
            if (sel == null || !(sel.Tag is string key)) return;

            CurrentTab.SizeFilterKey = key;
            SyncFilterCombosFromTab(CurrentTab);
            ApplyFilterSortAndRenderAsync(true);
        }

        private void ClearAllFiltersForCurrentTab()
        {
            ExplorerTab tab = CurrentTab;
            if (tab == null) return;

            tab.FilterKey = "all";
            tab.DateFilterKey = "all";
            tab.SizeFilterKey = "all";
            tab.HistoryFilterKey = "all";
            tab.CustomDateFrom = null;
            tab.CustomDateTo = null;
            ClearSearchUiAndQuery(tab);
            SyncFilterCombosFromTab(tab);
            RenderFilterPills();

            if (_state.Preferences.RecursiveSearch && !tab.IsHistoryView)
            {
                LoadTabContent(tab, true);
            }
            else
            {
                ApplyFilterSortAndRenderAsync(true);
            }
        }

        private bool PromptCustomDateRange(DateTime? initialFrom, DateTime? initialTo, out DateTime? outFrom, out DateTime? outTo)
        {
            outFrom = initialFrom;
            outTo = initialTo;

            Window dialog = new Window
            {
                Title = "Filtrar por Período",
                Width = 340,
                Height = 195,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Background = ThemeResources.BgPanel,
                Foreground = ThemeResources.TextPrimary,
                WindowStyle = WindowStyle.ToolWindow
            };

            StackPanel panel = new StackPanel { Margin = new Thickness(14) };
            panel.Children.Add(new TextBlock
            {
                Text = "Informe as datas no formato dd/mm/aaaa (deixe em branco se desejar):",
                Foreground = ThemeResources.TextSecondary,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });

            Grid fields = new Grid();
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel col1 = new StackPanel();
            col1.Children.Add(new TextBlock { Text = "De:", Foreground = ThemeResources.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 0, 0, 3) });
            TextBox fromBox = new TextBox
            {
                Text = (initialFrom ?? DateTime.Today.AddDays(-7)).ToString("dd/MM/yyyy"),
                Background = ThemeResources.BgCanvas,
                Foreground = ThemeResources.TextPrimary,
                BorderBrush = ThemeResources.BorderStrong,
                CaretBrush = ThemeResources.TextPrimary,
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 12
            };
            col1.Children.Add(fromBox);
            Grid.SetColumn(col1, 0);
            fields.Children.Add(col1);

            StackPanel col2 = new StackPanel();
            col2.Children.Add(new TextBlock { Text = "Até:", Foreground = ThemeResources.TextMuted, FontSize = 10.5, Margin = new Thickness(0, 0, 0, 3) });
            TextBox toBox = new TextBox
            {
                Text = (initialTo ?? DateTime.Today).ToString("dd/MM/yyyy"),
                Background = ThemeResources.BgCanvas,
                Foreground = ThemeResources.TextPrimary,
                BorderBrush = ThemeResources.BorderStrong,
                CaretBrush = ThemeResources.TextPrimary,
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 12
            };
            col2.Children.Add(toBox);
            Grid.SetColumn(col2, 2);
            fields.Children.Add(col2);

            panel.Children.Add(fields);

            bool accepted = false;
            DateTime? parsedFrom = null;
            DateTime? parsedTo = null;

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };
            Button cancel = new Button
            {
                Content = "Cancelar",
                Style = (Style)ThemeResources.DarkResources["SecondaryButtonStyle"],
                Margin = new Thickness(0, 0, 8, 0)
            };
            cancel.Click += (s, e) => dialog.Close();

            Button ok = new Button
            {
                Content = "Aplicar",
                Style = (Style)ThemeResources.DarkResources["AccentButtonStyle"],
                IsDefault = true
            };
            ok.Click += (s, e) =>
            {
                DateTime tmp;
                CultureInfo ptBr = CultureInfo.GetCultureInfo("pt-BR");
                string fTxt = (fromBox.Text ?? string.Empty).Trim();
                string tTxt = (toBox.Text ?? string.Empty).Trim();

                if (!string.IsNullOrEmpty(fTxt))
                {
                    if (!DateTime.TryParseExact(fTxt, new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd" }, ptBr, DateTimeStyles.None, out tmp))
                    {
                        ShowToast("Data inicial inválida (use dd/mm/aaaa).");
                        return;
                    }
                    parsedFrom = tmp.Date;
                }
                if (!string.IsNullOrEmpty(tTxt))
                {
                    if (!DateTime.TryParseExact(tTxt, new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd" }, ptBr, DateTimeStyles.None, out tmp))
                    {
                        ShowToast("Data final inválida (use dd/mm/aaaa).");
                        return;
                    }
                    parsedTo = tmp.Date;
                }
                accepted = true;
                dialog.Close();
            };

            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            panel.Children.Add(buttons);
            dialog.Content = panel;
            fromBox.Focus();
            fromBox.SelectAll();
            dialog.ShowDialog();

            outFrom = parsedFrom;
            outTo = parsedTo;
            return accepted;
        }

        private void LoadTabContent(ExplorerTab tab, bool clearThumbQueue)
        {
            if (tab == null) return;

            CancelBrowse();
            if (clearThumbQueue)
            {
                _thumbService.CancelPendingFolderWork();
            }

            _browseCts = new CancellationTokenSource();
            CancellationToken ct = _browseCts.Token;

            if (tab.IsHistoryView)
            {
                _fsService.StopWatching();
                List<FileEntry> histEntries = new List<FileEntry>();
                foreach (HistoryItem h in _state.History)
                {
                    FileEntry entry = FileSystemService.CreateEntryFromPath(h.FullPath);
                    if (entry != null)
                    {
                        entry.HistoryAction = h.LastAction;
                        entry.HistoryTimestamp = h.GetAccessedLocalTime();
                        entry.IsHistoryPinned = h.IsPinned;
                        histEntries.Add(entry);
                    }
                }
                _rawEntries = histEntries;
                ApplyFilterSortAndRenderAsync(true);
                return;
            }

            string folder = tab.CurrentPath;
            bool recursive = _state.Preferences.RecursiveSearch && !string.IsNullOrWhiteSpace(tab.SearchQuery);
            string query = tab.SearchQuery;
            bool showHidden = _state.Preferences.ShowHiddenFiles;
            bool isUnc = IsUncPath(folder);

            _statusCountText.Text = isUnc
                ? (recursive ? "Buscando no servidor..." : "Conectando ao servidor...")
                : (recursive ? "Buscando em subpastas..." : "Carregando...");

            Task.Run(() =>
            {
                if (ct.IsCancellationRequested) return Tuple.Create(false, new List<FileEntry>());
                bool exists = Directory.Exists(folder);
                if (!exists)
                {
                    return Tuple.Create(false, new List<FileEntry>());
                }

                List<FileEntry> entries = recursive
                    ? _fsService.SearchRecursive(folder, query, showHidden, ct)
                    : _fsService.EnumerateDirectory(folder, showHidden);
                return Tuple.Create(true, entries);
            }, ct).ContinueWith(t =>
            {
                if (ct.IsCancellationRequested || t.IsFaulted) return;
                bool exists = t.Result.Item1;
                List<FileEntry> loaded = t.Result.Item2 ?? new List<FileEntry>();

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ct.IsCancellationRequested || !ReferenceEquals(CurrentTab, tab)) return;
                    if (!exists)
                    {
                        _fsService.StopWatching();
                        _rawEntries = new List<FileEntry>();
                        _visibleEntries = new List<FileEntry>();
                        _browserView.SetItems(_visibleEntries, _state.Preferences.IsGridView, _state.Preferences.ThumbnailSize, false, ct, true);
                        ClearSelection();
                        _emptyOverlay.Visibility = Visibility.Visible;
                        _emptyText.Text = isUnc
                            ? "Servidor ou pasta de rede inacessível no momento:\n" + folder + "\n\nVerifique a rede e pressione F5 para tentar novamente."
                            : "Pasta não encontrada:\n" + folder;
                        _statusCountText.Text = "Pasta indisponível";
                        return;
                    }

                    _fsService.WatchDirectory(folder, loaded.Count);
                    _rawEntries = loaded;
                    ApplyFilterSortAndRenderAsync(true);
                }));
            });
        }

        private void ApplyFilterSortAndRenderAsync(bool scrollToTop)
        {
            ExplorerTab tab = CurrentTab;
            if (tab == null) return;

            CancelFilter();
            _filterCts = new CancellationTokenSource();
            CancellationToken filterCt = _filterCts.Token;
            CancellationToken thumbCt = _browseCts != null ? _browseCts.Token : CancellationToken.None;

            List<FileEntry> sourceSnapshot = _rawEntries;
            bool isHistory = tab.IsHistoryView;
            string filterKey = tab.FilterKey;
            string dateKey = tab.DateFilterKey;
            DateTime? customFrom = tab.CustomDateFrom;
            DateTime? customTo = tab.CustomDateTo;
            string sizeKey = tab.SizeFilterKey;
            string histKey = tab.HistoryFilterKey ?? "all";
            string search = tab.SearchQuery;
            string sortBy = _state.Preferences.SortBy;
            bool sortAsc = _state.Preferences.SortAscending;

            Task.Run(() =>
            {
                if (filterCt.IsCancellationRequested) return new List<FileEntry>();

                if (isHistory)
                {
                    IEnumerable<FileEntry> q = sourceSnapshot;
                    if (histKey == "pinned")
                    {
                        q = q.Where(e => e.IsHistoryPinned);
                    }
                    else if (histKey != "all")
                    {
                        q = q.Where(e => string.Equals(e.HistoryAction, histKey, StringComparison.OrdinalIgnoreCase));
                    }

                    if (!string.IsNullOrWhiteSpace(search))
                    {
                        string term = search.Trim();
                        q = q.Where(e =>
                            (!string.IsNullOrEmpty(e.Name) && e.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) ||
                            (!string.IsNullOrEmpty(e.DirectoryPath) && e.DirectoryPath.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0));
                    }

                    return q.OrderByDescending(e => e.IsHistoryPinned)
                        .ThenByDescending(e => e.HistoryTimestamp ?? DateTime.MinValue)
                        .ToList();
                }

                return FileSystemService.FilterAndSort(
                    sourceSnapshot,
                    filterKey,
                    dateKey,
                    customFrom,
                    customTo,
                    sizeKey,
                    search,
                    sortBy,
                    sortAsc);
            }, filterCt).ContinueWith(t =>
            {
                if (filterCt.IsCancellationRequested || t.IsFaulted) return;
                List<FileEntry> filtered = t.Result ?? new List<FileEntry>();

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (filterCt.IsCancellationRequested || !ReferenceEquals(CurrentTab, tab)) return;

                    _visibleEntries = filtered;
                    ClearSelection();
                    _browserView.SetItems(
                        _visibleEntries,
                        _state.Preferences.IsGridView,
                        _state.Preferences.ThumbnailSize,
                        isHistory,
                        thumbCt,
                        scrollToTop);

                    if (_visibleEntries.Count == 0)
                    {
                        _emptyOverlay.Visibility = Visibility.Visible;
                        _emptyText.Text = isHistory
                            ? "Nenhum arquivo no histórico para este filtro."
                            : (tab.HasActiveFilters()
                                ? "Nenhum item corresponde aos filtros/pesquisa atuais.\nClique em \"✕ Limpar\" para ver toda a pasta."
                                : "Esta pasta está vazia.");
                    }
                    else
                    {
                        _emptyOverlay.Visibility = Visibility.Collapsed;
                    }

                    _btnClearAllFilters.Visibility = tab.HasActiveFilters() ? Visibility.Visible : Visibility.Collapsed;
                    UpdateStatusBarCount();
                }));
            });
        }

        private void UpdateStatusBarCount()
        {
            int shown = _visibleEntries.Count;
            int rawTotal = _rawEntries.Count;
            int sel = _selectedEntries.Count;
            bool filtered = CurrentTab != null && CurrentTab.HasActiveFilters() && shown != rawTotal;

            string summary = filtered
                ? string.Format("{0} de {1} itens (filtrado)", shown, rawTotal)
                : string.Format("{0} item(ns)", shown);

            if (!filtered && shown <= 2500)
            {
                int dirs = _visibleEntries.Count(e => e.IsDirectory);
                int cdr = _visibleEntries.Count(e => e.Category == FileCategory.Corel);
                int imgs = _visibleEntries.Count(e => e.Category == FileCategory.Image);
                List<string> parts = new List<string>();
                if (dirs > 0) parts.Add(dirs + " pasta(s)");
                if (cdr > 0) parts.Add(cdr + " Corel");
                if (imgs > 0) parts.Add(imgs + " img");
                if (parts.Count > 0) summary += " (" + string.Join(", ", parts) + ")";
            }

            if (sel > 0)
            {
                summary += string.Format(" • {0} sel.", sel);
            }
            _statusCountText.Text = summary;
        }

        // ==================== SELECTION, INTERACTION & DRAG ====================

        private void OnEntryClicked(FileEntry entry, MouseButtonEventArgs e)
        {
            Focus();
            if (entry == null) return;
            int idx = _visibleEntries.IndexOf(entry);
            if (idx < 0) return;

            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

            if (shift && _lastAnchorIndex >= 0 && _lastAnchorIndex < _visibleEntries.Count)
            {
                if (!ctrl) ClearSelectionInternal();
                int start = Math.Min(_lastAnchorIndex, idx);
                int end = Math.Max(_lastAnchorIndex, idx);
                for (int i = start; i <= end; i++)
                {
                    SelectEntry(_visibleEntries[i]);
                }
            }
            else if (ctrl)
            {
                if (entry.IsSelected) DeselectEntry(entry);
                else
                {
                    SelectEntry(entry);
                    _lastAnchorIndex = idx;
                }
            }
            else
            {
                ClearSelectionInternal();
                SelectEntry(entry);
                _lastAnchorIndex = idx;
            }

            _previewPane.ShowEntry(entry);
            UpdateStatusBarCount();
        }

        private void ActivateEntry(FileEntry entry)
        {
            if (entry == null) return;
            if (entry.IsDirectory)
            {
                NavigateCurrentTab(entry.FullPath, true);
                return;
            }

            if (string.Equals(entry.Extension, ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string target = FileSystemService.ResolveShortcutTarget(entry.FullPath);
                if (!string.IsNullOrEmpty(target))
                {
                    if (Directory.Exists(target) || IsUncPath(target))
                    {
                        NavigateCurrentTab(target, true);
                        return;
                    }
                    if (File.Exists(target))
                    {
                        ExecuteActionOutcome(_corelBridge.SmartActivateFile(target), target);
                        return;
                    }
                }
            }

            ExecuteActionOutcome(_corelBridge.SmartActivateFile(entry.FullPath), entry.FullPath);
        }

        private void OnEntryDragStarted(FileEntry dragged)
        {
            if (dragged == null) return;

            List<string> paths = _selectedEntries.Contains(dragged) && _selectedEntries.Count > 1
                ? _selectedEntries.Where(x => x.ExistsOnDisk).Select(x => x.FullPath).ToList()
                : new List<string> { dragged.FullPath };

            if (paths.Count == 0) return;

            try
            {
                DataObject data = new DataObject(DataFormats.FileDrop, paths.ToArray());
                DragDrop.DoDragDrop(this, data, DragDropEffects.Copy | DragDropEffects.Link);

                if (!dragged.IsDirectory && FileSystemService.IsImportableGraphic(dragged.Extension))
                {
                    StateStore.RecordHistory(_state, dragged.FullPath, "Arrastado");
                    SaveState();
                    _sidebar.RenderHistory(_state.History);
                }
            }
            catch
            {
                // Ignore cancelled OS drag-drop
            }
        }

        private void SelectEntry(FileEntry entry)
        {
            if (!entry.IsSelected)
            {
                entry.IsSelected = true;
                _selectedEntries.Add(entry);
            }
        }

        private void DeselectEntry(FileEntry entry)
        {
            if (entry.IsSelected)
            {
                entry.IsSelected = false;
                _selectedEntries.Remove(entry);
            }
        }

        private void ClearSelection()
        {
            ClearSelectionInternal();
            _previewPane.ShowEntry(null);
            UpdateStatusBarCount();
        }

        private void ClearSelectionInternal()
        {
            foreach (FileEntry entry in _selectedEntries)
            {
                entry.IsSelected = false;
            }
            _selectedEntries.Clear();
        }

        private ContextMenu BuildEntryContextMenu(FileEntry entry, bool isHistoryMode)
        {
            ContextMenu menu = new ContextMenu();

            if (entry.IsDirectory)
            {
                AddMenuItem(menu, "Abrir pasta", () => NavigateCurrentTab(entry.FullPath, true));
                AddMenuItem(menu, "Abrir em nova aba", () => AddNewTab(entry.FullPath));
                menu.Items.Add(new Separator());
                AddMenuItem(menu, IsPathFavorite(entry.FullPath) ? "Já está nos Favoritos" : "Salvar nos Favoritos",
                    () => AddFavoriteFolder(entry.FullPath));
                AddMenuItem(menu, "Abrir no Windows Explorer", () => CorelBridge.RevealInWindowsExplorer(entry.FullPath));
                return menu;
            }

            bool isMulti = _selectedEntries.Count > 1 && _selectedEntries.Contains(entry);
            if (isMulti)
            {
                List<string> importables = _selectedEntries
                    .Where(x => !x.IsDirectory && x.ExistsOnDisk && FileSystemService.IsImportableGraphic(x.Extension))
                    .Select(x => x.FullPath)
                    .ToList();

                AddMenuItem(menu, string.Format("Importar {0} selecionados", importables.Count), () =>
                {
                    ActionOutcome res = _corelBridge.ImportFiles(importables, false);
                    foreach (string p in importables) StateStore.RecordHistory(_state, p, "Importado");
                    SaveState();
                    RefreshSidebar();
                    ShowToast(res.Message);
                });
                AddMenuItem(menu, "Importar selecionados (centralizados)", () =>
                {
                    ActionOutcome res = _corelBridge.ImportFiles(importables, true);
                    foreach (string p in importables) StateStore.RecordHistory(_state, p, "Importado");
                    SaveState();
                    RefreshSidebar();
                    ShowToast(res.Message);
                });
                menu.Items.Add(new Separator());
            }
            else
            {
                AddMenuItem(menu, "Abrir / Importar (Inteligente)", () => ActivateEntry(entry));
                if (FileSystemService.IsCorelDocument(entry.Extension))
                {
                    AddMenuItem(menu, "Abrir como Documento", () => ExecuteActionOutcome(_corelBridge.OpenDocument(entry.FullPath), entry.FullPath));
                }
                if (FileSystemService.IsImportableGraphic(entry.Extension))
                {
                    AddMenuItem(menu, "Importar no documento ativo", () => ExecuteActionOutcome(_corelBridge.ImportFile(entry.FullPath, false), entry.FullPath));
                    AddMenuItem(menu, "Importar centralizado na página", () => ExecuteActionOutcome(_corelBridge.ImportFile(entry.FullPath, true), entry.FullPath));
                }
                menu.Items.Add(new Separator());
                AddMenuItem(menu, "Pré-visualizar ampliado (Espaço)", () => OpenQuickLook(entry));
            }

            if (isHistoryMode)
            {
                HistoryItem histItem = _state.History.FirstOrDefault(
                    h => string.Equals(StateStore.NormalizePath(h.FullPath), StateStore.NormalizePath(entry.FullPath), StringComparison.OrdinalIgnoreCase));
                if (histItem != null)
                {
                    menu.Items.Add(new Separator());
                    AddMenuItem(menu, histItem.IsPinned ? "Desafixar do histórico" : "Fixar no histórico", () =>
                    {
                        histItem.IsPinned = !histItem.IsPinned;
                        SaveState();
                        RefreshSidebar();
                        LoadTabContent(CurrentTab, false);
                    });
                    AddMenuItem(menu, "Abrir pasta do arquivo", () =>
                    {
                        if (!string.IsNullOrEmpty(entry.DirectoryPath))
                        {
                            NavigateCurrentTab(entry.DirectoryPath, true);
                        }
                    });
                    AddMenuItem(menu, "Remover do histórico", () =>
                    {
                        _state.History.Remove(histItem);
                        SaveState();
                        RefreshSidebar();
                        LoadTabContent(CurrentTab, false);
                    });
                }
            }

            menu.Items.Add(new Separator());
            AddMenuItem(menu, "Abrir no aplicativo padrão", () => ExecuteActionOutcome(CorelBridge.OpenWithSystemDefault(entry.FullPath), entry.FullPath));
            AddMenuItem(menu, "Mostrar no Windows Explorer", () => CorelBridge.RevealInWindowsExplorer(entry.FullPath));
            AddMenuItem(menu, "Copiar caminho completo", () =>
            {
                try
                {
                    Clipboard.SetText(entry.FullPath);
                    ShowToast("Caminho copiado.");
                }
                catch { }
            });

            return menu;
        }

        private void ExecuteActionOutcome(ActionOutcome outcome, string filePath)
        {
            if (outcome == null) return;
            if (!string.IsNullOrEmpty(outcome.ActionLabel) && !string.IsNullOrEmpty(filePath))
            {
                StateStore.RecordHistory(_state, filePath, outcome.ActionLabel);
                SaveState();
                RefreshSidebar();
            }
            ShowToast(outcome.Message);
        }

        // ==================== QUICK LOOK & VIEW HELPERS ====================

        private void OpenQuickLook(FileEntry entry)
        {
            if (entry == null || entry.IsDirectory) return;
            _quickLook.Show(entry);
        }

        private void StepQuickLook(int delta)
        {
            List<FileEntry> files = _visibleEntries.Where(e => !e.IsDirectory).ToList();
            if (files.Count == 0) return;

            FileEntry current = _selectedEntries.FirstOrDefault(e => !e.IsDirectory);
            int idx = current != null ? files.IndexOf(current) : -1;
            int nextIdx = idx < 0 ? 0 : (idx + delta + files.Count) % files.Count;
            FileEntry next = files[nextIdx];

            ClearSelectionInternal();
            SelectEntry(next);
            _previewPane.ShowEntry(next);
            _quickLook.Show(next);
            UpdateStatusBarCount();
        }

        private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            string txt = _searchBox.Text ?? string.Empty;
            _searchPlaceholder.Visibility = string.IsNullOrEmpty(txt) ? Visibility.Visible : Visibility.Collapsed;
            _btnClearSearch.Visibility = string.IsNullOrEmpty(txt) ? Visibility.Collapsed : Visibility.Visible;

            if (CurrentTab == null) return;
            CurrentTab.SearchQuery = txt;
            _btnClearAllFilters.Visibility = CurrentTab.HasActiveFilters() ? Visibility.Visible : Visibility.Collapsed;

            if (_searchDebounceTimer == null)
            {
                _searchDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
                _searchDebounceTimer.Tick += (s2, e2) =>
                {
                    _searchDebounceTimer.Stop();
                    if (CurrentTab == null) return;
                    if (_state.Preferences.RecursiveSearch && !CurrentTab.IsHistoryView)
                    {
                        LoadTabContent(CurrentTab, true);
                    }
                    else
                    {
                        ApplyFilterSortAndRenderAsync(true);
                    }
                };
            }
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Start();
        }

        private void SetViewMode(bool isGrid)
        {
            if (_state.Preferences.IsGridView == isGrid) return;
            _state.Preferences.IsGridView = isGrid;
            UpdateViewButtonsVisual();
            SaveState();
            _browserView.SetViewSettings(isGrid, _state.Preferences.ThumbnailSize);
        }

        private void SetSortBy(string sortKey, bool ascending)
        {
            if (string.IsNullOrEmpty(sortKey)) return;
            _state.Preferences.SortBy = sortKey;
            _state.Preferences.SortAscending = ascending;

            _suppressSortComboEvents = true;
            try
            {
                SelectComboByTag(_sortCombo, sortKey);
            }
            finally
            {
                _suppressSortComboEvents = false;
            }

            UpdateViewButtonsVisual();
            SaveState();
            ApplyFilterSortAndRenderAsync(false);
        }

        public void ToggleSortColumn(string sortKey)
        {
            if (string.Equals(_state.Preferences.SortBy, sortKey, StringComparison.OrdinalIgnoreCase))
            {
                _state.Preferences.SortAscending = !_state.Preferences.SortAscending;
                UpdateViewButtonsVisual();
                SaveState();
                ApplyFilterSortAndRenderAsync(false);
                return;
            }

            bool defaultAsc = string.Equals(sortKey, "Name", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(sortKey, "Type", StringComparison.OrdinalIgnoreCase);
            SetSortBy(sortKey, defaultAsc);
        }

        private void UpdateViewButtonsVisual()
        {
            bool grid = _state.Preferences.IsGridView;
            _btnGridMode.Background = grid ? ThemeResources.BgSelected : Brushes.Transparent;
            _btnListMode.Background = !grid ? ThemeResources.BgSelected : Brushes.Transparent;
            _zoomSlider.IsEnabled = grid;
            _zoomSlider.Opacity = grid ? 1.0 : 0.35;

            _btnSortDir.Content = _state.Preferences.SortAscending ? "↑" : "↓";
            if (string.Equals(_state.Preferences.SortBy, "Modified", StringComparison.OrdinalIgnoreCase))
            {
                _btnSortDir.ToolTip = _state.Preferences.SortAscending
                    ? "Mais antigos primeiro (clique para inverter)"
                    : "Mais recentes primeiro (clique para inverter)";
            }
            else
            {
                _btnSortDir.ToolTip = "Inverter ordem";
            }

            _btnPreviewToggle.Background = _state.Preferences.PreviewVisible ? ThemeResources.BgSelected : Brushes.Transparent;
            _btnSidebarToggle.Background = _state.Preferences.SidebarVisible ? ThemeResources.BgSelected : Brushes.Transparent;
            UpdateListHeaderVisuals();
        }

        private void UpdateListHeaderVisuals()
        {
            if (_listHeaderBar == null) return;
            bool isHist = CurrentTab != null && CurrentTab.IsHistoryView;
            _listHeaderBar.Visibility = (!_state.Preferences.IsGridView && !isHist) ? Visibility.Visible : Visibility.Collapsed;

            string activeSort = _state.Preferences.SortBy ?? "Name";
            string arrow = _state.Preferences.SortAscending ? " ▲" : " ▼";

            SetHeaderAppearance(_hdrNameBtn, "Nome", "Name", activeSort, arrow);
            SetHeaderAppearance(_hdrTypeBtn, "Tipo", "Type", activeSort, arrow);
            SetHeaderAppearance(_hdrSizeBtn, "Tam.", "Size", activeSort, arrow);
            SetHeaderAppearance(_hdrModifiedBtn, "Última mod.", "Modified", activeSort, arrow);
        }

        private static void SetHeaderAppearance(Button btn, string label, string key, string activeSort, string arrow)
        {
            if (btn == null) return;
            bool isActive = string.Equals(key, activeSort, StringComparison.OrdinalIgnoreCase);
            btn.Content = isActive ? (label + arrow) : label;
            btn.Foreground = isActive ? ThemeResources.AccentBlueHover : ThemeResources.TextSecondary;
            btn.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
        }

        private void UpdateRecursiveButtonVisual()
        {
            bool rec = _state.Preferences.RecursiveSearch;
            _btnRecursive.Background = rec ? ThemeResources.AccentBlue : Brushes.Transparent;
            _btnRecursive.Foreground = rec ? Brushes.White : ThemeResources.TextMuted;
        }

        private void ToggleSidebar()
        {
            bool show = !_state.Preferences.SidebarVisible;
            _state.Preferences.SidebarVisible = show;
            _sidebar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _sidebarSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _sidebarColumn.Width = show ? new GridLength(_state.Preferences.SidebarWidth) : new GridLength(0);
            _sidebarSplitterCol.Width = show ? new GridLength(4) : new GridLength(0);
            UpdateViewButtonsVisual();
            SaveState();
        }

        private void TogglePreviewPane()
        {
            bool show = !_state.Preferences.PreviewVisible;
            _state.Preferences.PreviewVisible = show;
            _previewPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _previewSplitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _previewRow.Height = show ? new GridLength(_state.Preferences.PreviewHeight) : new GridLength(0);
            _previewSplitterRow.Height = show ? new GridLength(4) : new GridLength(0);
            UpdateViewButtonsVisual();
            SaveState();
        }

        private static void SelectComboByTag(ComboBox combo, string tag)
        {
            foreach (object obj in combo.Items)
            {
                ComboBoxItem item = obj as ComboBoxItem;
                if (item != null && string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        private void SaveState()
        {
            _state.Tabs.Clear();
            foreach (ExplorerTab tab in _tabs)
            {
                _state.Tabs.Add(new SavedTab
                {
                    Id = tab.Id,
                    Title = tab.Title,
                    Path = tab.CurrentPath,
                    IsPinned = tab.IsPinned,
                    FilterKey = tab.FilterKey,
                    IsHistoryTab = tab.IsHistoryView
                });
            }
            _state.ActiveTabIndex = _activeTabIndex;
            _stateStore.Save(_state);
        }

        private void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            _statusToastText.Text = message;
            if (_toastTimer == null)
            {
                _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                _toastTimer.Tick += (s, e) =>
                {
                    _toastTimer.Stop();
                    _statusToastText.Text = string.Empty;
                };
            }
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void CancelBrowse()
        {
            if (_browseCts != null)
            {
                _browseCts.Cancel();
                _browseCts.Dispose();
                _browseCts = null;
            }
        }

        private void CancelFilter()
        {
            if (_filterCts != null)
            {
                _filterCts.Cancel();
                _filterCts.Dispose();
                _filterCts = null;
            }
        }

        private static Button MakeIconButton(string iconData, string tooltip, Action onClick)
        {
            Button btn = new Button
            {
                Content = ThemeResources.CreateIcon(iconData, ThemeResources.TextSecondary, 12.5),
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                Padding = new Thickness(4, 3.5, 4, 3.5),
                Margin = new Thickness(0, 0, 1.5, 0),
                ToolTip = tooltip
            };
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private static void AddMenuItem(ContextMenu menu, string header, Action onClick)
        {
            MenuItem item = new MenuItem { Header = header };
            item.Click += (s, e) => onClick();
            menu.Items.Add(item);
        }

        // ==================== SMOKE TEST & LIFECYCLE ====================

        public static void RunSmokeTest()
        {
            string tempRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CorelExplorer_Smoke_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            string subDir = System.IO.Path.Combine(tempRoot, "Assets");
            Directory.CreateDirectory(subDir);
            string nestedDir = System.IO.Path.Combine(subDir, "Cliente A");
            Directory.CreateDirectory(nestedDir);
            string statePath = System.IO.Path.Combine(tempRoot, "state.json");
            string samplePng = System.IO.Path.Combine(subDir, "sample.png");

            try
            {
                using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(16, 16))
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.Clear(System.Drawing.Color.DeepSkyBlue);
                    bmp.Save(samplePng, System.Drawing.Imaging.ImageFormat.Png);
                }

                // 1. Test Win32 FindFirstFileExW enumeration
                FileSystemService fs = new FileSystemService();
                List<FileEntry> dirItems = fs.EnumerateDirectory(subDir, false);
                if (dirItems.Count != 2)
                {
                    throw new InvalidOperationException("Win32 EnumerateDirectory expected 2 items, got " + dirItems.Count);
                }

                // 2. Test Date ("1h", "today"), Type & Size filters
                List<FileEntry> lastHourOnly = FileSystemService.FilterAndSort(dirItems, "all", "1h", null, null, "all", "", "Name", true);
                if (lastHourOnly.Count != 2)
                {
                    throw new InvalidOperationException("Last 1h date filter expected 2 items.");
                }
                List<FileEntry> todayOnly = FileSystemService.FilterAndSort(dirItems, "all", "today", null, null, "all", "", "Name", true);
                if (todayOnly.Count != 2)
                {
                    throw new InvalidOperationException("Today date filter expected 2 items.");
                }
                List<FileEntry> foldersOnly = FileSystemService.FilterAndSort(dirItems, "folders", "all", null, null, "all", "", "Name", true);
                if (foldersOnly.Count != 1 || !foldersOnly[0].IsDirectory)
                {
                    throw new InvalidOperationException("Folders filter failed.");
                }
                List<FileEntry> smallFiles = FileSystemService.FilterAndSort(dirItems, "all", "all", null, null, "small", "", "Name", true);
                if (smallFiles.Count != 1 || smallFiles[0].IsDirectory)
                {
                    throw new InvalidOperationException("Small size filter failed.");
                }

                // 3. Test v1 -> v2 schema migration
                string v1Json = "{\"Tabs\":[{\"Id\":\"t1\",\"Title\":\"Desktop\",\"Path\":\"" +
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory).Replace("\\", "\\\\") +
                    "\",\"IsPinned\":false,\"FilterKey\":\"all\",\"IsHistoryTab\":false}],\"ActiveTabIndex\":0,\"Favorites\":[],\"History\":[],\"Preferences\":{\"IsGridView\":true,\"ThumbnailSize\":124,\"SidebarVisible\":true,\"SidebarWidth\":170,\"PreviewVisible\":true,\"PreviewHeight\":151,\"SortBy\":\"Name\",\"SortAscending\":true}}";
                File.WriteAllText(statePath, v1Json);

                StateStore store = new StateStore(statePath);
                DockerUI ui = new DockerUI((Corel.Interop.VGCore.Application)null, store);

                if (!ui._state.Favorites.Any(f => string.Equals(f.Path, StateStore.ServerArtesPath, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException("v1->v2 migration did not add Setor de Artes favorite.");
                }

                // 4. Verify Windows Explorer search behavior: typing search then entering a folder clears search automatically
                ui.NavigateCurrentTab(subDir, true);
                ui._searchBox.Text = "Cliente";
                ui.CurrentTab.SearchQuery = "Cliente";
                ui.NavigateCurrentTab(nestedDir, true);
                if (!string.IsNullOrEmpty(ui.CurrentTab.SearchQuery) || !string.IsNullOrEmpty(ui._searchBox.Text))
                {
                    throw new InvalidOperationException("Navigating into a folder did not clear SearchQuery (Windows Explorer behavior).");
                }

                // 5. Verify VirtualizedBrowserView binds 5,000 synthetic items smoothly in both Grid and List mode
                List<FileEntry> stress = new List<FileEntry>(5000);
                for (int i = 0; i < 5000; i++)
                {
                    stress.Add(new FileEntry
                    {
                        Name = "Cliente_" + i,
                        FullPath = "C:\\fake\\Cliente_" + i,
                        IsDirectory = true,
                        BadgeText = "PASTA",
                        BadgeColorHex = "#3B82F6",
                        LastWriteTime = DateTime.Now
                    });
                }
                Stopwatch sw = Stopwatch.StartNew();
                ui._browserView.SetItems(stress, true, 104, false, CancellationToken.None, true);
                ui._browserView.SetViewSettings(false, 104);
                sw.Stop();
                if (sw.ElapsedMilliseconds > 1000)
                {
                    throw new InvalidOperationException("VirtualizedBrowserView 5k bind took too long: " + sw.ElapsedMilliseconds + "ms");
                }

                // 5b. Regression test: detached DataTemplate rows must resolve BrowserHost & double-clicking folder navigates into it
                FileEntry nestedFolderEntry = dirItems.First(e => e.IsDirectory);
                ui._browserView.VerifyDetachedTemplateHostResolution(nestedFolderEntry);
                ui.NavigateCurrentTab(subDir, true);
                ui._browserView.NotifyItemDoubleClicked(nestedFolderEntry);
                if (!string.Equals(StateStore.NormalizePath(ui.CurrentTab.CurrentPath), StateStore.NormalizePath(nestedDir), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Double-click on folder entry did not navigate into folder.");
                }

                // 5c. Verify ToggleSortColumn("Modified") defaults to newest first (SortAscending == false), then flips
                ui.ToggleSortColumn("Modified");
                if (!string.Equals(ui._state.Preferences.SortBy, "Modified", StringComparison.OrdinalIgnoreCase) || ui._state.Preferences.SortAscending)
                {
                    throw new InvalidOperationException("ToggleSortColumn('Modified') did not default to newest first.");
                }
                ui.ToggleSortColumn("Modified");
                if (!ui._state.Preferences.SortAscending)
                {
                    throw new InvalidOperationException("Second ToggleSortColumn('Modified') did not toggle SortAscending.");
                }

                // 6. Verify thumbnail extraction & persistence
                ui.AddFavoriteFolder(subDir, "Pasta Teste");
                ui.OpenOrFocusHistoryTab();
                StateStore.RecordHistory(ui._state, samplePng, "Importado");
                ui.SaveState();

                PreviewPayload payload = ui._thumbService.RequestHighResPreviewAsync(samplePng, 128, CancellationToken.None).GetAwaiter().GetResult();
                if (payload == null || payload.Image == null)
                {
                    throw new InvalidOperationException("ThumbnailService failed to decode sample PNG.");
                }

                ExplorerState reloaded = store.Load();
                if (reloaded.SchemaVersion != StateStore.CurrentSchemaVersion)
                {
                    throw new InvalidOperationException("SchemaVersion was not persisted.");
                }

                fs.Dispose();
                ui.Shutdown();
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }
        }

        public void Shutdown()
        {
            _isDisposed = true;
            CancelBrowse();
            CancelFilter();
            _fsService.Dispose();
            _thumbService.Dispose();
            _corelBridge.Dispose();
        }
    }
}
