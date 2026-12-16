using Smellyriver.TankInspector.Modeling;
﻿using Smellyriver.TankInspector.DataAnalysis;
using Smellyriver.Wpf.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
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
            ? "Add the tank in the hangar with \"Add current tank\". Each tank keeps the modules, equipment, crew and shell it had when you added it."
            : $"{this.Columns.Count} of {MaxTanks} tanks. The first tank is the base; green = better, red = worse.";

        public ICommand AddCurrentTankCommand { get; }
        public ICommand AddReferenceTankCommand { get; }
        public ICommand ClearCommand { get; }

        public CompareViewModel(MainWindowViewModel owner)
            : base(owner)
        {
            this.AddCurrentTankCommand = new RelayCommand(() => this.AddTank(this.Owner.Hangar?.Tank));
            this.AddReferenceTankCommand = new RelayCommand(() => this.AddTank(this.Owner.Hangar?.ReferenceTank));
            this.ClearCommand = new RelayCommand(this.Clear);
        }

        public override void Show()
        {
            // first time: start with the hangar tank against its reference tank
            if (this.Columns.Count == 0)
            {
                var hangar = this.Owner.Hangar;
                if (hangar?.Tank != null)
                    this.Columns.Add(new CompareColumn(this, hangar.Tank));
                if (hangar?.ReferenceTank != null && hangar.ReferenceTank != hangar.Tank && hangar.ReferenceTank.Tank is Smellyriver.TankInspector.Modeling.Tank)
                    this.Columns.Add(new CompareColumn(this, hangar.ReferenceTank));
            }

            // the current tank may have been reconfigured since the table was built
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
