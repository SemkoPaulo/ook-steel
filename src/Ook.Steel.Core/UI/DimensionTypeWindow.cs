using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Ook.Steel.Core.UI
{
    /// <summary>The line "Dimension Type" under the button "Dimensions": the dimension types of the project.</summary>
    class DimensionTypeWindow : Window
    {
        public string Key { get; private set; }

        public DimensionTypeWindow(List<ScheduleOffer> types, string present)
        {
            Title = Lang.T("Dimension type"); FontFamily = Look.Font; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Look.OwnByRevit(this);
            var sp = new StackPanel { Margin = new Thickness(12), Width = 360 };
            var list = new ListBox { MaxHeight = 260, MinHeight = 90, ItemsSource = types.Select(t => new TextBlock { Text = t.Label, Tag = t.Key, Padding = new Thickness(2) }).ToList(), SelectedIndex = Math.Max(0, types.FindIndex(t => t.Key == present)) };
            sp.Children.Add(list);
            sp.Children.Add(new TextBlock { Text = Lang.T("The button Dimensions uses this type from now on. To change it: the arrow under the button. To remove the dimensions, select them in the view and delete them."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var ok = new Button { Content = "OK", MinWidth = 80, IsDefault = true, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(8, 3, 8, 3) };
            var cancel = new Button { Content = Lang.T("Cancel"), MinWidth = 80, IsCancel = true, Padding = new Thickness(8, 3, 8, 3) };
            void Take() { if (list.SelectedItem is TextBlock t) { Key = (string)t.Tag; DialogResult = true; } }
            ok.Click += (s, e) => Take(); list.MouseDoubleClick += (s, e) => Take();
            bar.Children.Add(ok); bar.Children.Add(cancel); sp.Children.Add(bar); Content = sp;
            Loaded += (s, e) => { list.ScrollIntoView(list.SelectedItem); list.Focus(); };
        }
    }
}
