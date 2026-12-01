using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ZeroStrap.UI.ViewModels.Shell;

namespace ZeroStrap.UI.Elements.Controls
{
    /// <summary>Sessions per day for the last 7 days as a small bar chart (oldest left, today right). Theme brushes only.</summary>
    public partial class WeekBars : UserControl
    {
        private const double PlotHeight = 64;

        public static readonly DependencyProperty DaysProperty =
            DependencyProperty.Register(nameof(Days), typeof(IReadOnlyList<HomeDayBucket>), typeof(WeekBars),
                new PropertyMetadata(null, (d, _) => ((WeekBars)d).Rebuild()));

        public WeekBars()
        {
            InitializeComponent();
        }

        public IReadOnlyList<HomeDayBucket>? Days
        {
            get => (IReadOnlyList<HomeDayBucket>?)GetValue(DaysProperty);
            set => SetValue(DaysProperty, value);
        }

        private void Rebuild()
        {
            Root.Children.Clear();
            Root.ColumnDefinitions.Clear();

            var days = Days;

            if (days is null || days.Count == 0)
                return;

            int max = Math.Max(1, days.Max(d => d.Sessions));
            var today = days[^1].Date;

            for (int i = 0; i < days.Count; i++)
            {
                Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var day = days[i];
                var slot = new Grid { Background = Brushes.Transparent, ToolTip = HomeLogic.DayTooltip(day) };
                slot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(PlotHeight) });
                slot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
                slot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(slot, i);

                // the bar takes the middle 60% of the slot (side gaps scale with the slot width)
                var barArea = new Grid { VerticalAlignment = VerticalAlignment.Bottom };
                barArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                barArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                barArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                if (day.Sessions > 0)
                {
                    var bar = new Border
                    {
                        Height = Math.Max(4, Math.Round(PlotHeight * day.Sessions / max)),
                        CornerRadius = new CornerRadius(4, 4, 0, 0),
                        VerticalAlignment = VerticalAlignment.Bottom
                    };
                    bar.SetResourceReference(Border.BackgroundProperty, "AccentFillColorDefaultBrush");
                    Grid.SetColumn(bar, 1);
                    barArea.Children.Add(bar);
                }

                Grid.SetRow(barArea, 0);
                slot.Children.Add(barArea);

                var baseline = new Border();
                baseline.SetResourceReference(Border.BackgroundProperty, "DividerStrokeColorDefaultBrush");
                Grid.SetRow(baseline, 1);
                slot.Children.Add(baseline);

                bool isToday = day.Date == today;
                var label = new TextBlock
                {
                    Text = HomeLogic.DayLetter(day.Date),
                    FontSize = 11,
                    FontWeight = isToday ? FontWeights.SemiBold : FontWeights.Normal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 4, 0, 0)
                };
                label.SetResourceReference(TextBlock.ForegroundProperty, isToday ? "TextFillColorPrimaryBrush" : "TextFillColorTertiaryBrush");
                Grid.SetRow(label, 2);
                slot.Children.Add(label);

                Root.Children.Add(slot);
            }
        }
    }
}
