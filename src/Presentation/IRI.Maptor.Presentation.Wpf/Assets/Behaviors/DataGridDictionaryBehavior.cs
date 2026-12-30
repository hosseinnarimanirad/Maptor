using System;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Controls;

using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.Converters;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Common.Attributes;

namespace IRI.Maptor.Presentation.Wpf.Behaviors;


public static class DataGridDictionaryBehavior
{
    public static readonly DependencyProperty GenerateColumnsFromDictionaryProperty =
        DependencyProperty.RegisterAttached(
            "GenerateColumnsFromDictionary",
            typeof(bool),
            typeof(DataGridDictionaryBehavior),
            new PropertyMetadata(false, OnGenerateColumnsFromDictionaryChanged));

    public static bool GetGenerateColumnsFromDictionary(DependencyObject obj) =>
        (bool)obj.GetValue(GenerateColumnsFromDictionaryProperty);

    public static void SetGenerateColumnsFromDictionary(DependencyObject obj, bool value) =>
        obj.SetValue(GenerateColumnsFromDictionaryProperty, value);

    private static void OnGenerateColumnsFromDictionaryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DataGrid grid)
        {
            if ((bool)e.NewValue)
            {
                grid.AutoGenerateColumns = false; // We control columns
                grid.Loaded -= Grid_Loaded;
                grid.Loaded += Grid_Loaded;
            }
            else
            {
                grid.Loaded -= Grid_Loaded;
            }
        }
    }

    public static void Regenerate(object sender)
    {
        Grid_Loaded(sender, new RoutedEventArgs());
    }

    private static void Grid_Loaded(object sender, RoutedEventArgs e)
    {
        // The columns come from the fields of the tab (the DataContext), not from the rows. ItemsSource is not
        // looked at: when the DataContext changes, this runs before the ItemsSource binding has its new value,
        // so the first table opened after every table was closed still had no rows here and got no columns.
        if (sender is not DataGrid grid) return;

        // Clear existing generated columns
        grid.Columns.Clear();

        //var items = grid.ItemsSource as IEnumerable<Feature<IRI.Maptor.Core.Common.Primitives.Point>>;
        //if (items == null) return;

        var presenter = grid.DataContext as SelectedLayer;

        if (presenter is null || presenter.Fields.IsNullOrEmpty())
            return;

        var keys = presenter.Fields.Select(a => a.Name).ToList();

        // Create editable columns bound to Attributes[key]
        foreach (var key in keys)
        {
            var field = presenter?.Fields?.FirstOrDefault(f => f.Name == key.ToString());

            if (field == null)
                continue;

            // geometry, types the client cannot name, rowversion and unreadable fields have no column
            if (!FeatureTableHelper.IsDisplayableField(field))
                continue;

            var dataType = field.ResolveDataType();

            DataGridColumn? column = null;
            var isColumnReadOnly = !field.CanWrite;

            var domain = field.Domain;

            if (domain is not null)
            {
                column = new DataGridComboBoxColumn
                {
                    Header = field.Alias,
                    ItemsSource = domain.GetStoredValues().ToList(),
                    SelectedItemBinding = new Binding($"Attributes[{key}]")
                    {
                        Mode = BindingMode.TwoWay,
                        UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                    }
                };
            }
            //if (string.Equals(typeName, "System.Boolean", StringComparison.OrdinalIgnoreCase))
            else if (dataType == FieldDataType.Boolean)
            {
                column = new DataGridCheckBoxColumn
                {
                    Header = field.Alias,
                    Binding = new Binding($"Attributes[{key}]")
                    {
                        Mode = BindingMode.TwoWay,
                        UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                    }
                };
            }
            else if (dataType == FieldDataType.DateTime)
            //else if (string.Equals(typeName, "System.DateTime", StringComparison.OrdinalIgnoreCase))
            {
                column = new DataGridTemplateColumn
                {
                    Header = field.Alias,
                    CellTemplate = CreateDateDisplayTemplate($"Attributes[{key}]", field.DisplayFormat),
                    CellEditingTemplate = CreateDateEditingTemplate($"Attributes[{key}]")
                };
            }
            //else if (typeName.StartsWith("System.Int", StringComparison.OrdinalIgnoreCase) ||
            //         typeName.StartsWith("System.Decimal", StringComparison.OrdinalIgnoreCase) ||
            //         typeName.StartsWith("System.Double", StringComparison.OrdinalIgnoreCase) ||
            //         typeName.StartsWith("System.Single", StringComparison.OrdinalIgnoreCase))
            else if (dataType.IsNumeric())
            {
                column = new DataGridTextColumn
                {
                    Header = field.Alias,
                    Binding = new Binding($"Attributes[{key}]")
                    {
                        Mode = BindingMode.TwoWay,
                        UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
                        StringFormat = field.DisplayFormat ?? "0,0.####"
                    },
                    ElementStyle = new Style(typeof(TextBlock))
                    {
                        Setters = { new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right) }
                    },
                    EditingElementStyle = new Style(typeof(TextBox))
                    {
                        Setters = { new Setter(TextBox.TextAlignmentProperty, TextAlignment.Right) }
                    },
                };
            }
            //else if (string.Equals(typeName, "System.String", StringComparison.OrdinalIgnoreCase))
            else if (dataType == FieldDataType.Text)
            {
                column = new DataGridTextColumn
                {
                    Header = field.Alias,
                    Binding = new Binding($"Attributes[{key}]")
                    {
                        Mode = BindingMode.TwoWay,
                        UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                    },
                    ElementStyle = CreateStringElementStyle(typeof(TextBlock), $"Attributes[{key}]", field.TextDirection),
                    EditingElementStyle = CreateStringElementStyle(typeof(TextBox), $"Attributes[{key}]", field.TextDirection)
                };
            }
            else
            {
                // Fallback
                column = new DataGridTextColumn
                {
                    Header = field.Alias,
                    Binding = new Binding($"Attributes[{key}]")
                    {
                        Mode = BindingMode.TwoWay,
                        UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                    }
                };
            }

            if (column != null)
            {
                column.IsReadOnly = isColumnReadOnly;

                // sorting/filtering are handled at the view-model level over the full
                // (unpaged) feature list; the DataGrid only ever sees the current page
                column.CanUserSort = false;

                var filterVm = presenter.FilterManager?.GetFilter(field.Name);

                if (filterVm != null &&
                    grid.TryFindResource("IRI.Maptor.Templates.FeatureTable.ColumnHeader") is DataTemplate headerTemplate)
                {
                    column.Header = filterVm;
                    column.HeaderTemplate = headerTemplate;
                }
            }

            grid.Columns.Add(column);
        }
    }

    private static DataTemplate CreateDateDisplayTemplate(string bindingPath, string? format = null)
    {
        var template = new DataTemplate();
        var factory = new FrameworkElementFactory(typeof(TextBlock));
        factory.SetBinding(TextBlock.TextProperty, new Binding(bindingPath)
        {
            Mode = BindingMode.OneWay,
            Converter = new LocalizedDateTimeConverter { Format = format }
        });
        template.VisualTree = factory;
        return template;
    }

    // Helper for the date editing template: a cell shows its date in the language's calendar and is edited in it
    private static DataTemplate CreateDateEditingTemplate(string bindingPath)
    {
        var template = new DataTemplate();

        var factory = new FrameworkElementFactory(typeof(MaptorDatePicker));
        factory.SetResourceReference(FrameworkElement.StyleProperty, "IRI.Maptor.Styles.MaptorDatePicker.Small");
        factory.SetValue(FrameworkElement.MarginProperty, new Thickness(0));
        factory.SetBinding(MaptorDatePicker.SelectedDateProperty, new Binding(bindingPath)
        {
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });

        template.VisualTree = factory;
        return template;
    }

    /// <summary>
    /// Builds the element/editing style for a string column.
    /// When <paramref name="textDirection"/> is <see cref="FieldTextDirection.Auto"/> the existing
    /// content-sniffing converter is used (DataTrigger). When it is explicit the direction is fixed
    /// directly as a setter and the auto-detection trigger is omitted entirely.
    /// </summary>
    private static Style CreateStringElementStyle(Type targetType, string bindingPath, FieldTextDirection textDirection)
    {
        var style = new Style(targetType);

        if (textDirection == FieldTextDirection.Auto)
        {
            // Default LTR, switch to RTL when content is detected as RTL.
            style.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight));
            if (targetType == typeof(TextBlock))
                style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.NoWrap));

            style.Triggers.Add(new DataTrigger
            {
                Binding = new Binding(bindingPath) { Converter = new RtlFlowDirectionConverter() },
                Value = FlowDirection.RightToLeft,
                Setters = { new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.RightToLeft) }
            });
        }
        else
        {
            var direction = textDirection == FieldTextDirection.RightToLeft
                ? FlowDirection.RightToLeft
                : FlowDirection.LeftToRight;

            style.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, direction));
            if (targetType == typeof(TextBlock))
                style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.NoWrap));
        }

        return style;
    }
}
