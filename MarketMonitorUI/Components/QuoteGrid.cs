using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;

namespace MarketMonitorUI.Components;

public class QuoteGrid : DataGrid
{
    protected override Type StyleKeyOverride => typeof(DataGrid);

    public QuoteGrid()
    {
        IsReadOnly = true;
        AutoGenerateColumns = false;
    }

    internal ColumnLayout[] CaptureLayout() => Columns.Select(column =>
        new ColumnLayout(column.SortMemberPath, column.DisplayIndex, column.Width.Value, column.Width.UnitType)).ToArray();

    internal void RestoreLayout(ColumnLayout[] layout)
    {
        var columns = Columns.ToDictionary(column => column.SortMemberPath);
        foreach (var saved in layout.OrderBy(column => column.Index))
        {
            if (!columns.TryGetValue(saved.Property, out var column))
                continue;

            if (saved.Index >= 0 && saved.Index < Columns.Count)
                column.DisplayIndex = saved.Index;
            if (double.IsFinite(saved.Width) && saved.Width >= 0 && Enum.IsDefined(saved.Unit))
                column.Width = new DataGridLength(saved.Width, saved.Unit);
        }
    }

    internal sealed record ColumnLayout(string Property, int Index, double Width, DataGridLengthUnitType Unit);

    public void AddTextColumn(string title, string property, string? format = null) =>
        Columns.Add(new DataGridTextColumn
        {
            Header = title,
            SortMemberPath = property,
            Binding = new ReflectionBinding(property) { Mode = BindingMode.OneWay, StringFormat = format },
        });

    public void AddQuoteColumn(string title, string property, string? format = null,
        IValueConverter? converter = null, bool isVariation = false) =>
        Columns.Add(new DataGridTemplateColumn
        {
            Header = title,
            SortMemberPath = property,
            CellTemplate = new FuncDataTemplate<object>((_, _) =>
            {
                var cell = new QuoteValue
                {
                    Margin = new Thickness(8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsVariation = isVariation,
                };
                if (isVariation)
                    cell.Bind(QuoteValue.SignedValueProperty, new ReflectionBinding(property) { Mode = BindingMode.OneWay });
                cell.Bind(TextBlock.TextProperty, new ReflectionBinding(property)
                {
                    Mode = BindingMode.OneWay,
                    StringFormat = format,
                    Converter = converter,
                });
                return cell;
            }, supportsRecycling: true),
        });
}
