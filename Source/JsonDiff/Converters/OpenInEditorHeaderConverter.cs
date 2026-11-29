using System.Globalization;
using System.Windows;
using System.Windows.Data;
using JsonDiff.ViewModels;

namespace JsonDiff.Converters;

/// <summary>
/// The "Open in …" menu text for a row; bound values are the row and its <see cref="FilePaneViewModel"/>.
/// </summary>
public sealed class OpenInEditorHeaderConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values is [var row, FilePaneViewModel pane] ? pane.OpenInEditorHeader(row) : DependencyProperty.UnsetValue;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
