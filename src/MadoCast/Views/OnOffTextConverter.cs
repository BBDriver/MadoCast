using System;
using System.Globalization;
using System.Windows.Data;

namespace MadoCast.Views
{
    /// <summary>切替えスイッチの横に「オン」「オフ」と書く（Windows 11 の設定と同じ）。</summary>
    public sealed class OnOffTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool b && b ? "オン" : "オフ";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
