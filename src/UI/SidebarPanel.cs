using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CorelExplorer.Models;
using CorelExplorer.Services;

namespace CorelExplorer.UI
{
    public sealed class SidebarPanel : Border
    {
        private readonly StackPanel _favoritesList;
        private readonly StackPanel _quickAccessList;
        private readonly StackPanel _historyList;
        private readonly StackPanel _drivesList;

        private readonly TextBlock _favoritesEmptyHint;
        private readonly TextBlock _quickAccessLoadingHint;
        private readonly TextBlock _historyEmptyHint;

        private readonly FrameworkElement _favoritesChevron;
        private readonly FrameworkElement _quickAccessChevron;
        private readonly FrameworkElement _historyChevron;
        private readonly FrameworkElement _drivesChevron;

        private bool _favExpanded = true;
        private bool _quickExpanded = true;
        private bool _histExpanded = true;
        private bool _drivesExpanded = false;

        public event Action<string, bool> NavigateRequested; // (path, openInNewTab)
        public event Action<string> AddFavoriteFolderRequested;
        public event Action<string, string> AddCustomFavoriteRequested; // (path, name)
        public event Action<FavoriteFolder> RemoveFavoriteRequested;
        public event Action<FavoriteFolder, string> RenameFavoriteRequested;
        public event Action<FavoriteFolder, int> MoveFavoriteRequested;
        public event Action RefreshQuickAccessRequested;
        public event Action OpenFullHistoryTabRequested;
        public event Action<HistoryItem> HistoryPreviewRequested;
        public event Action<HistoryItem> HistoryActivateRequested;
        public event Action<HistoryItem> HistoryImportRequested;
        public event Action<HistoryItem> HistoryTogglePinRequested;
        public event Action<HistoryItem> HistoryRemoveRequested;
        public event Action<string, bool> SectionExpandedChanged;

        public SidebarPanel()
        {
            Background = ThemeResources.BgPanel;
            BorderBrush = ThemeResources.BorderSubtle;
            BorderThickness = new Thickness(0, 0, 1, 0);
            AllowDrop = true;

            DragOver += OnSidebarDragOver;
            Drop += OnSidebarDrop;

            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(0, 4, 0, 8);

            // Section 1: FAVORITOS
            _favoritesList = new StackPanel();
            _favoritesEmptyHint = new TextBlock
            {
                Text = "Clique em + ou ★ para favoritar",
                Foreground = ThemeResources.TextMuted,
                FontSize = 10.5,
                FontStyle = FontStyles.Italic,
                Margin = new Thickness(12, 2, 8, 6),
                TextWrapping = TextWrapping.Wrap
            };
            StackPanel favContainer = new StackPanel();
            favContainer.Children.Add(_favoritesList);
            favContainer.Children.Add(_favoritesEmptyHint);

            root.Children.Add(CreateAccordionHeader(
                "FAVORITOS",
                "+",
                "Adicionar pasta local ou caminho de rede (\\\\servidor\\pasta)",
                () => PromptAddFavoriteFolder(),
                "favorites",
                favContainer,
                out _favoritesChevron));
            root.Children.Add(favContainer);

            // Section 2: ACESSO RÁPIDO DO WINDOWS
            _quickAccessList = new StackPanel();
            _quickAccessLoadingHint = new TextBlock
            {
                Text = "Carregando Acesso Rápido...",
                Foreground = ThemeResources.TextMuted,
                FontSize = 10.5,
                FontStyle = FontStyles.Italic,
                Margin = new Thickness(12, 2, 8, 6)
            };
            StackPanel quickContainer = new StackPanel();
            quickContainer.Children.Add(_quickAccessLoadingHint);
            quickContainer.Children.Add(_quickAccessList);

            root.Children.Add(CreateAccordionHeader(
                "ACESSO RÁPIDO",
                "↻",
                "Atualizar Acesso Rápido do Windows",
                () =>
                {
                    Action h = RefreshQuickAccessRequested;
                    if (h != null) h();
                },
                "quickaccess",
                quickContainer,
                out _quickAccessChevron));
            root.Children.Add(quickContainer);

            // Section 3: HISTÓRICO
            _historyList = new StackPanel();
            _historyEmptyHint = new TextBlock
            {
                Text = "Nenhum arquivo recente",
                Foreground = ThemeResources.TextMuted,
                FontSize = 10.5,
                FontStyle = FontStyles.Italic,
                Margin = new Thickness(12, 2, 8, 6)
            };
            StackPanel histContainer = new StackPanel();
            histContainer.Children.Add(_historyList);
            histContainer.Children.Add(_historyEmptyHint);

            root.Children.Add(CreateAccordionHeader(
                "HISTÓRICO",
                "Tudo",
                "Abrir aba de Histórico Completo",
                () =>
                {
                    Action h = OpenFullHistoryTabRequested;
                    if (h != null) h();
                },
                "history",
                histContainer,
                out _historyChevron));
            root.Children.Add(histContainer);

            // Section 4: UNIDADES / DISCOS
            _drivesList = new StackPanel();
            root.Children.Add(CreateAccordionHeader(
                "UNIDADES",
                null,
                null,
                null,
                "drives",
                _drivesList,
                out _drivesChevron));
            root.Children.Add(_drivesList);

            scroll.Content = root;
            Child = scroll;

            RefreshDrives();
        }

        public void ApplySectionStates(bool favExpanded, bool quickExpanded, bool histExpanded, bool drivesExpanded)
        {
            _favExpanded = favExpanded;
            _quickExpanded = quickExpanded;
            _histExpanded = histExpanded;
            _drivesExpanded = drivesExpanded;

            SetContainerVisibility(_favoritesChevron, GetParentContainer(_favoritesList), favExpanded);
            SetContainerVisibility(_quickAccessChevron, GetParentContainer(_quickAccessList), quickExpanded);
            SetContainerVisibility(_historyChevron, GetParentContainer(_historyList), histExpanded);
            SetContainerVisibility(_drivesChevron, _drivesList, drivesExpanded);
        }

        private static UIElement GetParentContainer(UIElement child)
        {
            FrameworkElement fe = child as FrameworkElement;
            return fe != null ? fe.Parent as UIElement : null;
        }

        private UIElement CreateAccordionHeader(
            string title,
            string actionLabel,
            string actionTooltip,
            Action onAction,
            string sectionKey,
            UIElement targetContainer,
            out FrameworkElement chevronOut)
        {
            Border wrapper = new Border
            {
                Background = Brushes.Transparent,
                Margin = new Thickness(2, 6, 4, 2),
                Padding = new Thickness(4, 3, 2, 3),
                CornerRadius = new CornerRadius(3),
                Cursor = Cursors.Hand
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            System.Windows.Shapes.Path chevron = ThemeResources.CreateIcon(ThemeResources.IconChevronDown, ThemeResources.TextMuted, 10);
            chevron.Margin = new Thickness(2, 0, 4, 0);
            chevron.VerticalAlignment = VerticalAlignment.Center;
            chevronOut = chevron;
            Grid.SetColumn(chevron, 0);
            grid.Children.Add(chevron);

            TextBlock lbl = new TextBlock
            {
                Text = title,
                Foreground = ThemeResources.TextMuted,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(lbl, 1);
            grid.Children.Add(lbl);

            if (!string.IsNullOrEmpty(actionLabel) && onAction != null)
            {
                Button btn = new Button
                {
                    Content = actionLabel,
                    Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                    Foreground = ThemeResources.AccentBlue,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Padding = new Thickness(5, 0, 5, 0),
                    ToolTip = actionTooltip
                };
                btn.Click += (s, e) =>
                {
                    e.Handled = true;
                    onAction();
                };
                Grid.SetColumn(btn, 2);
                grid.Children.Add(btn);
            }

            wrapper.Child = grid;
            wrapper.MouseEnter += (s, e) => wrapper.Background = ThemeResources.BgCard;
            wrapper.MouseLeave += (s, e) => wrapper.Background = Brushes.Transparent;
            wrapper.MouseLeftButtonUp += (s, e) =>
            {
                bool next = targetContainer.Visibility != Visibility.Visible;
                SetContainerVisibility(chevron, targetContainer, next);
                if (sectionKey == "favorites") _favExpanded = next;
                else if (sectionKey == "quickaccess") _quickExpanded = next;
                else if (sectionKey == "history") _histExpanded = next;
                else if (sectionKey == "drives") _drivesExpanded = next;

                Action<string, bool> h = SectionExpandedChanged;
                if (h != null) h(sectionKey, next);
            };

            return wrapper;
        }

        private static void SetContainerVisibility(FrameworkElement chevron, UIElement container, bool expanded)
        {
            if (container != null)
            {
                container.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            }
            System.Windows.Shapes.Path p = chevron as System.Windows.Shapes.Path;
            if (p != null)
            {
                p.Data = Geometry.Parse(expanded ? ThemeResources.IconChevronDown : ThemeResources.IconChevronRight);
            }
        }

        public void RenderFavorites(IList<FavoriteFolder> favorites, string activeFolderPath)
        {
            _favoritesList.Children.Clear();
            if (favorites == null || favorites.Count == 0)
            {
                _favoritesEmptyHint.Visibility = Visibility.Visible;
                return;
            }

            _favoritesEmptyHint.Visibility = Visibility.Collapsed;
            string normActive = StateStore.NormalizePath(activeFolderPath);

            for (int i = 0; i < favorites.Count; i++)
            {
                FavoriteFolder fav = favorites[i];
                bool isCurrent = !string.IsNullOrEmpty(normActive) &&
                                 string.Equals(StateStore.NormalizePath(fav.Path), normActive, StringComparison.OrdinalIgnoreCase);

                _favoritesList.Children.Add(CreateFavoriteItem(fav, i, favorites.Count, isCurrent));
            }
        }

        private UIElement CreateFavoriteItem(FavoriteFolder fav, int index, int totalCount, bool isCurrent)
        {
            Border row = new Border
            {
                Background = isCurrent ? ThemeResources.BgSelected : Brushes.Transparent,
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(5, 1, 5, 1),
                Padding = new Thickness(6, 4, 4, 4),
                Cursor = Cursors.Hand,
                ToolTip = fav.Path
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            bool isUnc = !string.IsNullOrEmpty(fav.Path) && fav.Path.StartsWith(@"\\");
            Brush folderColor = ThemeResources.BrushFromHex(fav.ColorHex, ThemeResources.GoldStar);
            UIElement icon = ThemeResources.CreateIcon(
                isUnc ? ThemeResources.IconNetwork : ThemeResources.IconFolder,
                folderColor,
                12);
            if (icon is FrameworkElement feIcon)
            {
                feIcon.Margin = new Thickness(0, 0, 6, 0);
                feIcon.VerticalAlignment = VerticalAlignment.Center;
            }
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            TextBlock title = new TextBlock
            {
                Text = fav.Name,
                Foreground = isCurrent ? ThemeResources.TextPrimary : ThemeResources.TextSecondary,
                FontSize = 11.5,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(title, 1);
            grid.Children.Add(title);

            Button newTabBtn = new Button
            {
                Content = "+",
                Style = (Style)ThemeResources.DarkResources["FlatIconButtonStyle"],
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(4, 0, 4, 0),
                ToolTip = "Abrir em nova aba",
                Visibility = Visibility.Collapsed
            };
            newTabBtn.Click += (s, e) =>
            {
                e.Handled = true;
                RaiseNavigate(fav.Path, true);
            };
            Grid.SetColumn(newTabBtn, 2);
            grid.Children.Add(newTabBtn);

            row.Child = grid;

            row.MouseEnter += (s, e) =>
            {
                if (!isCurrent) row.Background = ThemeResources.BgCardHover;
                newTabBtn.Visibility = Visibility.Visible;
            };
            row.MouseLeave += (s, e) =>
            {
                row.Background = isCurrent ? ThemeResources.BgSelected : Brushes.Transparent;
                newTabBtn.Visibility = Visibility.Collapsed;
            };

            row.MouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle)
                {
                    e.Handled = true;
                    RaiseNavigate(fav.Path, true);
                }
            };
            row.MouseLeftButtonUp += (s, e) =>
            {
                bool openNewTab = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                RaiseNavigate(fav.Path, openNewTab);
            };

            ContextMenu menu = new ContextMenu();
            AddMenuItem(menu, "Abrir nesta aba", () => RaiseNavigate(fav.Path, false));
            AddMenuItem(menu, "Abrir em nova aba", () => RaiseNavigate(fav.Path, true));
            menu.Items.Add(new Separator());
            AddMenuItem(menu, "Renomear favorito...", () => PromptRenameFavorite(fav));
            if (index > 0)
            {
                AddMenuItem(menu, "Mover para cima", () =>
                {
                    Action<FavoriteFolder, int> h = MoveFavoriteRequested;
                    if (h != null) h(fav, -1);
                });
            }
            if (index < totalCount - 1)
            {
                AddMenuItem(menu, "Mover para baixo", () =>
                {
                    Action<FavoriteFolder, int> h = MoveFavoriteRequested;
                    if (h != null) h(fav, 1);
                });
            }
            menu.Items.Add(new Separator());
            AddMenuItem(menu, "Abrir no Windows Explorer", () => CorelBridge.RevealInWindowsExplorer(fav.Path));
            AddMenuItem(menu, "Remover dos favoritos", () =>
            {
                Action<FavoriteFolder> h = RemoveFavoriteRequested;
                if (h != null) h(fav);
            });
            row.ContextMenu = menu;

            return row;
        }

        public void RenderWindowsQuickAccess(IList<QuickLocation> items, string activeFolderPath)
        {
            _quickAccessLoadingHint.Visibility = Visibility.Collapsed;
            _quickAccessList.Children.Clear();

            if (items == null || items.Count == 0)
            {
                _quickAccessLoadingHint.Text = "Nenhuma pasta no Acesso Rápido";
                _quickAccessLoadingHint.Visibility = Visibility.Visible;
                return;
            }

            string normActive = StateStore.NormalizePath(activeFolderPath);
            foreach (QuickLocation loc in items)
            {
                bool isCurrent = !string.IsNullOrEmpty(normActive) &&
                                 string.Equals(StateStore.NormalizePath(loc.Path), normActive, StringComparison.OrdinalIgnoreCase);
                _quickAccessList.Children.Add(CreateQuickLocationRow(loc, isCurrent));
            }
        }

        public void RefreshDrives()
        {
            _drivesList.Children.Clear();
            List<QuickLocation> drives = FileSystemService.GetDrives();
            foreach (QuickLocation loc in drives)
            {
                _drivesList.Children.Add(CreateQuickLocationRow(loc, false));
            }
        }

        private UIElement CreateQuickLocationRow(QuickLocation loc, bool isCurrent)
        {
            Border row = new Border
            {
                Background = isCurrent ? ThemeResources.BgSelected : Brushes.Transparent,
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(5, 1, 5, 1),
                Padding = new Thickness(6, 3.5, 4, 3.5),
                Cursor = Cursors.Hand,
                ToolTip = loc.Path
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            string iconData = loc.IsDrive
                ? ThemeResources.IconDrive
                : (loc.IsNetwork ? ThemeResources.IconNetwork : ThemeResources.IconFolder);
            Brush iconBrush = loc.IsDrive
                ? ThemeResources.TextSecondary
                : (loc.IsNetwork ? ThemeResources.SuccessGreen : ThemeResources.AccentBlue);

            UIElement icon = ThemeResources.CreateIcon(iconData, iconBrush, 12);
            if (icon is FrameworkElement fe)
            {
                fe.Margin = new Thickness(0, 0, 6, 0);
                fe.VerticalAlignment = VerticalAlignment.Center;
            }
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            TextBlock text = new TextBlock
            {
                Text = loc.Name,
                Foreground = isCurrent ? ThemeResources.TextPrimary : ThemeResources.TextSecondary,
                FontSize = 11.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            row.Child = grid;
            row.MouseEnter += (s, e) =>
            {
                if (!isCurrent) row.Background = ThemeResources.BgCardHover;
            };
            row.MouseLeave += (s, e) =>
            {
                row.Background = isCurrent ? ThemeResources.BgSelected : Brushes.Transparent;
            };
            row.MouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle)
                {
                    e.Handled = true;
                    RaiseNavigate(loc.Path, true);
                }
            };
            row.MouseLeftButtonUp += (s, e) =>
            {
                bool openNewTab = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                RaiseNavigate(loc.Path, openNewTab);
            };

            ContextMenu menu = new ContextMenu();
            AddMenuItem(menu, "Abrir nesta aba", () => RaiseNavigate(loc.Path, false));
            AddMenuItem(menu, "Abrir em nova aba", () => RaiseNavigate(loc.Path, true));
            if (!loc.IsDrive)
            {
                menu.Items.Add(new Separator());
                AddMenuItem(menu, "Salvar nos Favoritos", () =>
                {
                    Action<string, string> h = AddCustomFavoriteRequested;
                    if (h != null) h(loc.Path, loc.Name);
                });
            }
            menu.Items.Add(new Separator());
            AddMenuItem(menu, "Abrir no Windows Explorer", () => CorelBridge.RevealInWindowsExplorer(loc.Path));
            row.ContextMenu = menu;

            return row;
        }

        public void RenderHistory(IList<HistoryItem> historyItems)
        {
            _historyList.Children.Clear();
            if (historyItems == null || historyItems.Count == 0)
            {
                _historyEmptyHint.Visibility = Visibility.Visible;
                return;
            }

            _historyEmptyHint.Visibility = Visibility.Collapsed;
            int limit = Math.Min(6, historyItems.Count);
            for (int i = 0; i < limit; i++)
            {
                _historyList.Children.Add(CreateHistoryRow(historyItems[i]));
            }
        }

        private UIElement CreateHistoryRow(HistoryItem item)
        {
            Border row = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(5, 1, 5, 1),
                Padding = new Thickness(6, 3.5, 4, 3.5),
                Cursor = Cursors.Hand,
                ToolTip = string.Format("{0}\nAção: {1} • {2}",
                    item.FullPath,
                    item.LastAction,
                    item.GetAccessedLocalTime().ToString("dd/MM/yyyy HH:mm"))
            };

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string badge;
            string badgeColor;
            FileCategory cat = FileSystemService.ClassifyExtension(item.Extension, false);
            FileSystemService.GetBadgeInfo(item.Extension, cat, out badge, out badgeColor);

            Border dot = new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = ThemeResources.BrushFromHex(badgeColor),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(1, 0, 6, 0)
            };
            Grid.SetColumn(dot, 0);
            grid.Children.Add(dot);

            StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textCol.Children.Add(new TextBlock
            {
                Text = item.FileName,
                Foreground = ThemeResources.TextPrimary,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            textCol.Children.Add(new TextBlock
            {
                Text = string.Format("{0} • {1}", item.LastAction, FormatRelativeTime(item.GetAccessedLocalTime())),
                Foreground = ThemeResources.TextMuted,
                FontSize = 9.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(textCol, 1);
            grid.Children.Add(textCol);

            if (item.IsPinned)
            {
                UIElement pinIcon = ThemeResources.CreateIcon(ThemeResources.IconPin, ThemeResources.GoldStar, 9);
                if (pinIcon is FrameworkElement fe)
                {
                    fe.VerticalAlignment = VerticalAlignment.Center;
                    fe.Margin = new Thickness(3, 0, 0, 0);
                }
                Grid.SetColumn(pinIcon, 2);
                grid.Children.Add(pinIcon);
            }

            row.Child = grid;

            row.MouseEnter += (s, e) => row.Background = ThemeResources.BgCardHover;
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;

            DateTime lastClick = DateTime.MinValue;
            row.MouseLeftButtonUp += (s, e) =>
            {
                DateTime now = DateTime.UtcNow;
                if ((now - lastClick).TotalMilliseconds <= 380)
                {
                    lastClick = DateTime.MinValue;
                    Action<HistoryItem> act = HistoryActivateRequested;
                    if (act != null) act(item);
                }
                else
                {
                    lastClick = now;
                    Action<HistoryItem> prev = HistoryPreviewRequested;
                    if (prev != null) prev(item);
                }
            };

            ContextMenu menu = new ContextMenu();
            AddMenuItem(menu, "Abrir / Importar (Inteligente)", () =>
            {
                Action<HistoryItem> h = HistoryActivateRequested;
                if (h != null) h(item);
            });
            AddMenuItem(menu, "Importar no documento ativo", () =>
            {
                Action<HistoryItem> h = HistoryImportRequested;
                if (h != null) h(item);
            });
            menu.Items.Add(new Separator());
            AddMenuItem(menu, item.IsPinned ? "Desafixar do histórico" : "Fixar no histórico", () =>
            {
                Action<HistoryItem> h = HistoryTogglePinRequested;
                if (h != null) h(item);
            });
            AddMenuItem(menu, "Abrir pasta do arquivo", () =>
            {
                string dir = Path.GetDirectoryName(item.FullPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    RaiseNavigate(dir, false);
                }
            });
            AddMenuItem(menu, "Mostrar no Windows Explorer", () => CorelBridge.RevealInWindowsExplorer(item.FullPath));
            menu.Items.Add(new Separator());
            AddMenuItem(menu, "Remover do histórico", () =>
            {
                Action<HistoryItem> h = HistoryRemoveRequested;
                if (h != null) h(item);
            });
            row.ContextMenu = menu;

            return row;
        }

        private void PromptAddFavoriteFolder()
        {
            Window dialog = new Window
            {
                Title = "Adicionar Pasta Favorita",
                Width = 420,
                Height = 205,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Background = ThemeResources.BgPanel,
                Foreground = ThemeResources.TextPrimary,
                WindowStyle = WindowStyle.ToolWindow
            };

            StackPanel panel = new StackPanel { Margin = new Thickness(14) };
            panel.Children.Add(new TextBlock
            {
                Text = "Caminho da pasta local ou de rede (UNC):",
                Foreground = ThemeResources.TextSecondary,
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 4)
            });

            TextBox pathBox = new TextBox
            {
                Text = @"\\192.168.18.66\d\",
                Background = ThemeResources.BgCanvas,
                Foreground = ThemeResources.TextPrimary,
                BorderBrush = ThemeResources.BorderStrong,
                CaretBrush = ThemeResources.TextPrimary,
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 12
            };
            pathBox.SelectAll();
            panel.Children.Add(pathBox);

            panel.Children.Add(new TextBlock
            {
                Text = "Nome na barra lateral (opcional):",
                Foreground = ThemeResources.TextSecondary,
                FontSize = 11.5,
                Margin = new Thickness(0, 10, 0, 4)
            });

            TextBox nameBox = new TextBox
            {
                Text = string.Empty,
                Background = ThemeResources.BgCanvas,
                Foreground = ThemeResources.TextPrimary,
                BorderBrush = ThemeResources.BorderStrong,
                CaretBrush = ThemeResources.TextPrimary,
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 12
            };
            panel.Children.Add(nameBox);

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
                Content = "Salvar Favorito",
                Style = (Style)ThemeResources.DarkResources["AccentButtonStyle"],
                IsDefault = true
            };
            ok.Click += (s, e) =>
            {
                string rawPath = (pathBox.Text ?? string.Empty).Trim();
                string customName = (nameBox.Text ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(rawPath))
                {
                    Action<string, string> h = AddCustomFavoriteRequested;
                    if (h != null) h(rawPath, customName);
                }
                dialog.Close();
            };

            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            panel.Children.Add(buttons);
            dialog.Content = panel;
            pathBox.Focus();
            dialog.ShowDialog();
        }

        private void PromptRenameFavorite(FavoriteFolder fav)
        {
            Window dialog = new Window
            {
                Title = "Renomear Favorito",
                Width = 340,
                Height = 140,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Background = ThemeResources.BgPanel,
                Foreground = ThemeResources.TextPrimary,
                WindowStyle = WindowStyle.ToolWindow
            };

            StackPanel panel = new StackPanel { Margin = new Thickness(14) };
            panel.Children.Add(new TextBlock
            {
                Text = "Nome exibido na barra lateral:",
                Foreground = ThemeResources.TextSecondary,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 6)
            });

            TextBox box = new TextBox
            {
                Text = fav.Name,
                Background = ThemeResources.BgCanvas,
                Foreground = ThemeResources.TextPrimary,
                BorderBrush = ThemeResources.BorderStrong,
                CaretBrush = ThemeResources.TextPrimary,
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 12.5
            };
            box.SelectAll();
            panel.Children.Add(box);

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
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
                Content = "Salvar",
                Style = (Style)ThemeResources.DarkResources["AccentButtonStyle"],
                IsDefault = true
            };
            ok.Click += (s, e) =>
            {
                string val = (box.Text ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(val))
                {
                    Action<FavoriteFolder, string> h = RenameFavoriteRequested;
                    if (h != null) h(fav, val);
                }
                dialog.Close();
            };

            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            panel.Children.Add(buttons);
            dialog.Content = panel;
            box.Focus();
            dialog.ShowDialog();
        }

        private void OnSidebarDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Any(Directory.Exists))
                {
                    e.Effects = DragDropEffects.Link | DragDropEffects.Copy;
                    e.Handled = true;
                    return;
                }
            }
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void OnSidebarDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                return;
            }

            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null)
            {
                return;
            }

            foreach (string path in paths)
            {
                if (Directory.Exists(path))
                {
                    Action<string> h = AddFavoriteFolderRequested;
                    if (h != null) h(path);
                }
            }
            e.Handled = true;
        }

        private void RaiseNavigate(string path, bool newTab)
        {
            Action<string, bool> h = NavigateRequested;
            if (h != null) h(path, newTab);
        }

        private static void AddMenuItem(ContextMenu menu, string header, Action onClick)
        {
            MenuItem item = new MenuItem { Header = header };
            item.Click += (s, e) => onClick();
            menu.Items.Add(item);
        }

        public static string FormatRelativeTime(DateTime localTime)
        {
            TimeSpan diff = DateTime.Now - localTime;
            if (diff.TotalSeconds < 60) return "agora";
            if (diff.TotalMinutes < 60) return ((int)diff.TotalMinutes) + "m";
            if (diff.TotalHours < 24) return ((int)diff.TotalHours) + "h";
            if (diff.TotalDays < 2) return "ontem";
            if (diff.TotalDays < 30) return ((int)diff.TotalDays) + "d";
            return localTime.ToString("dd/MM/yy");
        }
    }
}
