using Smellyriver.TankInspector.Modeling;
using Smellyriver.TankInspector.DataAnalysis;
using Smellyriver.Wpf.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Smellyriver.TankInspector.UIComponents
{
    /// <summary>
    /// Side-by-side comparison table (like tanks.gg's Compare page): up to <see cref="MaxTanks"/> tanks in columns,
    /// every stat of the Data View in rows. The first column is the base; other columns are coloured green / red
    /// where they are better / worse than it. Each column keeps the configuration (modules, equipment, crew,
    /// shell) the tank had when it was added.
    /// </summary>
    internal class CompareViewModel : MainWindowOverlayViewModel
    {
        public const int MaxTanks = 4;

        public override bool IsFullWindow => false;

        public ObservableCollection<CompareColumn> Columns { get; } = new ObservableCollection<CompareColumn>();
        public ObservableCollection<CompareRow> Rows { get; } = new ObservableCollection<CompareRow>();

        public bool HasTanks => this.Columns.Count > 0;
        public bool CanAddTank => this.Columns.Count < MaxTanks;
        public string StatusText => this.Columns.Count == 0
            ? "Search for a tank above, or add the hangar tank with \"Add current tank\". Each tank keeps the modules, equipment, crew and shell it had when you added it."
            : $"{this.Columns.Count} of {MaxTanks} tanks. The first tank is the base; green = better, red = worse.";

        public ICommand AddCurrentTankCommand { get; }
        public ICommand AddReferenceTankCommand { get; }
        public ICommand ClearCommand { get; }
        public ICommand CopyCommand { get; }

        // ---- search box: add any tank without loading it in the hangar first ----
        public ObservableCollection<CompareSearchItem> SearchResults { get; } = new ObservableCollection<CompareSearchItem>();

        public bool HasSearchResults => this.SearchResults.Count > 0;

        private string _searchText = string.Empty;
        public string SearchText
        {
            get => _searchText;
            set
            {
                _searchText = value ?? string.Empty;
                this.RaisePropertyChanged(() => this.SearchText);
                this.UpdateSearchResults();
            }
        }

        private bool _showDifferencesOnly;
        /// <summary>Hide rows where every tank has the same value.</summary>
        public bool ShowDifferencesOnly
        {
            get => _showDifferencesOnly;
            set
            {
                _showDifferencesOnly = value;
                this.RaisePropertyChanged(() => this.ShowDifferencesOnly);
                this.Rebuild();
            }
        }

        private string _copyStatus = string.Empty;
        public string CopyStatus
        {
            get => _copyStatus;
            private set
            {
                _copyStatus = value;
                this.RaisePropertyChanged(() => this.CopyStatus);
            }
        }

        private bool _restoredSavedTanks;

        public CompareViewModel(MainWindowViewModel owner)
            : base(owner)
        {
            this.AddCurrentTankCommand = new RelayCommand(() => this.AddTank(this.Owner.Hangar?.Tank));
            this.AddReferenceTankCommand = new RelayCommand(() => this.AddTank(this.Owner.Hangar?.ReferenceTank));
            this.ClearCommand = new RelayCommand(this.Clear);
            this.CopyCommand = new RelayCommand(this.CopyTable);
        }

        public override void Hide()
        {
            this.SearchText = string.Empty;   // the results popup would otherwise float over the hangar
            base.Hide();
        }

        private void UpdateSearchResults()
        {
            this.SearchResults.Clear();
            var text = _searchText.Trim();
            if (text.Length >= 2 && Database.Current != null)
            {
                try
                {
                    foreach (var info in Database.Current.Search(text)
                                 .OrderBy(t => (t.ShortName ?? t.Name ?? string.Empty).StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                                 .ThenByDescending(t => t.Tier)
                                 .Take(12))
                        this.SearchResults.Add(new CompareSearchItem(this, info));
                }
                catch (Exception)
                {
                    // search is best-effort
                }
            }
            this.RaisePropertyChanged(() => this.HasSearchResults);
        }

        internal void AddSearchResult(CompareSearchItem item)
        {
            if (item == null || !this.CanAddTank)
                return;
            var tank = this.Owner.Hangar?.CreateCompareTank(item.Info);
            if (tank != null)
                this.AddTank(tank);
            this.SearchText = string.Empty;
        }

        private void RestoreSavedTanks()
        {
            if (_restoredSavedTanks)
                return;
            _restoredSavedTanks = true;
            try
            {
                var keys = (ApplicationSettings.Default.CompareTankKeys ?? string.Empty)
                    .Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var key in keys.Take(MaxTanks))
                {
                    var info = Database.Current?.GetTank(key) as ITankInfo;
                    if (info == null)
                        continue;
                    var tank = this.Owner.Hangar?.CreateCompareTank(info);
                    if (tank != null && this.Columns.Count < MaxTanks)
                        this.Columns.Add(new CompareColumn(this, tank));
                }
            }
            catch (Exception)
            {
                // a stale key list must never stop the Compare view from opening
            }
        }

        private void SaveTanks()
        {
            try
            {
                ApplicationSettings.Default.CompareTankKeys = string.Join("|",
                    this.Columns.Select(c => (c.Tank?.Tank as ITankInfo)?.ColonFullKey).Where(k => !string.IsNullOrEmpty(k)));
                ApplicationSettings.Default.Save();
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Copies the table as tab-separated text (pastes straight into Excel, Google Sheets or Discord).</summary>
        private void CopyTable()
        {
            if (this.Columns.Count == 0)
                return;
            var builder = new StringBuilder();
            builder.Append("Stat");
            foreach (var column in this.Columns)
                builder.Append('\t').Append(column.Name);
            builder.AppendLine();
            foreach (var row in this.Rows)
            {
                if (row.IsHeader || row.IsSubHeader)
                {
                    builder.AppendLine(row.Name);
                    continue;
                }
                builder.Append(row.Name.Trim());
                foreach (var cell in row.Cells)
                    builder.Append('\t').Append(cell.Text);
                builder.AppendLine();
            }
            try
            {
                Clipboard.SetText(builder.ToString());
                this.CopyStatus = "Copied";
            }
            catch (Exception)
            {
                this.CopyStatus = "Couldn't copy";
            }
        }

        public override void Show()
        {
            // first time: restore the tanks from last session, else start with the hangar tank against its reference tank
            if (this.Columns.Count == 0)
                this.RestoreSavedTanks();
            if (this.Columns.Count == 0)
            {
                var hangar = this.Owner.Hangar;
                if (hangar?.Tank != null)
                    this.Columns.Add(new CompareColumn(this, hangar.Tank));
                if (hangar?.ReferenceTank != null && hangar.ReferenceTank != hangar.Tank && hangar.ReferenceTank.Tank is Smellyriver.TankInspector.Modeling.Tank)
                    this.Columns.Add(new CompareColumn(this, hangar.ReferenceTank));
            }

            // the current tank may have been reconfigured since the table was built
            this.CopyStatus = string.Empty;
            this.Rebuild();
            base.Show();
        }

        /// <summary>Adds a tank (as currently configured) to the comparison.</summary>
        public void AddTank(TankViewModelBase tank)
        {
            if (tank == null || this.Columns.Any(c => c.Tank == tank) || this.Columns.Count >= MaxTanks)
                return;

            this.Columns.Add(new CompareColumn(this, tank));
            this.Rebuild();
        }

        internal void RemoveTank(CompareColumn column)
        {
            if (column == null)
                return;
            this.Columns.Remove(column);
            this.Rebuild();
        }

        internal void MakeBase(CompareColumn column)
        {
            if (column == null || this.Columns.IndexOf(column) <= 0)
                return;
            this.Columns.Remove(column);
            this.Columns.Insert(0, column);
            this.Rebuild();
        }

        private void Clear()
        {
            this.Columns.Clear();
            this.Rebuild();
        }

        private void Rebuild()
        {
            this.Rows.Clear();

            var tanks = this.Columns.Select(c => c.Tank).ToArray();
            for (var i = 0; i < this.Columns.Count; ++i)
                this.Columns[i].IsBase = i == 0;

            if (tanks.Length > 0)
            {
                var groups = this.Owner.Hangar?.DetailedDataView?.AllDataGroups;
                if (groups != null)
                {
                    foreach (var group in groups)
                    {
                        var rows = new List<CompareRow>();
                        foreach (var item in group.DataGroup.Items)
                            this.AddRows(rows, item, tanks, false);

                        if (_showDifferencesOnly && tanks.Length > 1)
                            rows = FilterDifferences(rows);

                        if (rows.Count == 0)
                            continue;

                        this.Rows.Add(CompareRow.Header(group.DataGroup.Name, tanks.Length));
                        foreach (var row in rows)
                            this.Rows.Add(row);
                    }
                }
            }

            this.RaisePropertyChanged(() => this.HasTanks);
            this.RaisePropertyChanged(() => this.CanAddTank);
            this.RaisePropertyChanged(() => this.StatusText);
            this.SaveTanks();
        }

        /// <summary>Drops rows whose cells are all the same, and sub-headers left with no rows under them.</summary>
        private static List<CompareRow> FilterDifferences(List<CompareRow> rows)
        {
            var kept = new List<CompareRow>();
            CompareRow pendingSubHeader = null;
            foreach (var row in rows)
            {
                if (row.IsSubHeader)
                {
                    pendingSubHeader = row;
                    continue;
                }
                var same = row.Cells.All(c => c.Text == row.Cells[0].Text);
                if (same)
                    continue;
                if (pendingSubHeader != null && row.IsSubItem)
                {
                    kept.Add(pendingSubHeader);
                    pendingSubHeader = null;
                }
                if (!row.IsSubItem)
                    pendingSubHeader = null;
                kept.Add(row);
            }
            return kept;
        }

        private void AddRows(List<CompareRow> rows, DataItemViewModelBase item, TankViewModelBase[] tanks, bool isSubItem)
        {
            if (item is ComplexDataItemViewModel complex)
            {
                var children = new List<CompareRow>();
                foreach (var child in complex.Items)
                    this.AddRows(children, child, tanks, true);
                if (children.Count == 0)
                    return;
                rows.Add(CompareRow.SubHeader(complex.Name, tanks.Length));
                rows.AddRange(children);
                return;
            }

            if (!(item is DataItemViewModel dataItem))
                return;

            var view = dataItem.ViewDescriptor;
            var descriptor = view.Descriptor;
            if (!tanks.Any(t => view.ShouldShowFor(t)))
                return;

            var cells = new CompareCell[tanks.Length];
            var any = false;
            for (var i = 0; i < tanks.Length; ++i)
            {
                cells[i] = new CompareCell();
                if (!view.ShouldShowFor(tanks[i]))
                {
                    cells[i].Text = "—";
                    continue;
                }

                try
                {
                    var value = descriptor.GetValue(tanks[i]);
                    if (!string.IsNullOrEmpty(value) && !string.IsNullOrEmpty(descriptor.Unit) && descriptor.Unit.Contains("{0}"))
                        value = string.Format(descriptor.Unit, value);
                    cells[i].Text = string.IsNullOrEmpty(value) ? "—" : value;
                    any |= !string.IsNullOrEmpty(value);
                }
                catch (Exception)
                {
                    cells[i].Text = "—";
                }

                if (i == 0 || descriptor.ComparationMode == ComparisonMode.NotComparable || !view.ShouldShowFor(tanks[0]))
                    continue;

                try
                {
                    // positive ratio = better than the base column (lower-is-better stats are already flipped)
                    descriptor.GetDeltaValue(tanks[i], tanks[0], out var ratio);
                    cells[i].SetRatio(ratio);
                }
                catch (Exception)
                {
                    // values that can't be compared stay uncoloured
                }
            }

            if (!any)
                return;

            rows.Add(new CompareRow
            {
                Name = isSubItem ? "    " + dataItem.Name : dataItem.Name,
                Description = descriptor.Description,
                IsSubItem = isSubItem,
                Cells = cells,
            });
        }
    }

    public sealed class CompareSearchItem
    {
        internal CompareSearchItem(CompareViewModel owner, ITankInfo info)
        {
            this.Info = info;
            this.Name = info.Name ?? info.ShortName ?? "?";
            this.Details = $"Tier {info.Tier} · {info.Class}";
            this.AddCommand = new RelayCommand(() => owner.AddSearchResult(this));
        }

        internal ITankInfo Info { get; }
        public string Name { get; }
        public string Details { get; }
        public ICommand AddCommand { get; }
    }

    public sealed class CompareColumn : NotificationObject
    {
        internal CompareColumn(CompareViewModel owner, TankViewModelBase tank)
        {
            this.Tank = tank;
            var info = tank.Tank as ITankInfo;
            this.Name = info?.Name ?? info?.ShortName ?? "?";
            this.Tier = info == null ? string.Empty : RomanNumber(info.Tier);
            this.RemoveCommand = new RelayCommand(() => owner.RemoveTank(this));
            this.MakeBaseCommand = new RelayCommand(() => owner.MakeBase(this));
            try
            {
                var modules = tank.LoadedModules;
                this.Configuration = string.Join(" · ", new[]
                {
                    modules?.Gun?.Gun?.Name,
                    modules?.Gun?.SelectedShell?.Name,
                }.Where(s => !string.IsNullOrWhiteSpace(s)));
            }
            catch (Exception)
            {
                this.Configuration = string.Empty;
            }
        }

        internal TankViewModelBase Tank { get; }

        public object TankObject => this.Tank;

        public string Name { get; }
        public string Tier { get; }
        public string Configuration { get; }
        public ICommand RemoveCommand { get; }
        public ICommand MakeBaseCommand { get; }

        private bool _isBase;
        public bool IsBase
        {
            get => _isBase;
            set
            {
                _isBase = value;
                this.RaisePropertyChanged(() => this.IsBase);
            }
        }

        private static string RomanNumber(int tier)
        {
            string[] numbers = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI" };
            return tier > 0 && tier < numbers.Length ? numbers[tier] : tier.ToString();
        }
    }

    public sealed class CompareRow
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public bool IsHeader { get; set; }
        public bool IsSubHeader { get; set; }
        public bool IsSubItem { get; set; }
        public CompareCell[] Cells { get; set; }

        internal static CompareRow Header(string name, int columns) => new CompareRow
        {
            Name = name,
            IsHeader = true,
            Cells = Enumerable.Range(0, columns).Select(_ => new CompareCell { Text = string.Empty }).ToArray(),
        };

        internal static CompareRow SubHeader(string name, int columns) => new CompareRow
        {
            Name = name,
            IsSubHeader = true,
            Cells = Enumerable.Range(0, columns).Select(_ => new CompareCell { Text = string.Empty }).ToArray(),
        };
    }

    public sealed class CompareCell
    {
        private static readonly Brush Neutral = Freeze(new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)));

        public string Text { get; set; }
        public Brush Background { get; private set; } = Neutral;
        public Brush Foreground { get; private set; } = Brushes.White;

        /// <summary>Colours the cell like tanks.gg: light green when better than the base, light red when worse,
        /// stronger the bigger the difference.</summary>
        internal void SetRatio(double ratio)
        {
            if (Math.Abs(ratio) < 0.005)
                return;

            var strength = Math.Min(1.0, 0.35 + Math.Abs(ratio) * 1.5);
            Color color;
            if (ratio > 0)
                color = Lerp(Color.FromRgb(200, 235, 190), Color.FromRgb(120, 200, 100), strength - 0.35);
            else
                color = Lerp(Color.FromRgb(240, 200, 200), Color.FromRgb(230, 60, 50), strength - 0.35);

            this.Background = Freeze(new SolidColorBrush(color));
            this.Foreground = Brushes.Black;
        }

        private static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        private static Brush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }
    }
}
