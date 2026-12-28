// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.


//
//  Purpose:	Converter classes for the Series and DataPoint properties.
//


using System.Collections;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Windows.Forms.DataVisualization.Charting.ChartTypes;
using System.Windows.Forms.DataVisualization.Charting.Data;

namespace System.Windows.Forms.DataVisualization.Charting;

/// <summary>
/// Chart area name converter. Displays list of available areas names
/// </summary>
internal sealed class SeriesAreaNameConverter : StringConverter
{
    #region Converter methods

    /// <summary>
    /// Standard values supported - return true
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values supported.</returns>
    public override bool GetStandardValuesSupported(ITypeDescriptorContext context)
    {
        return true;
    }

    /// <summary>
    /// Standard values are not exclusive - return false
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Non exclusive standard values.</returns>
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext context)
    {
        return false;
    }

    /// <summary>
    /// Fill in the list of the chart areas for the series.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values collection.</returns>
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
    {
        ArrayList values = [];

        Chart chart = ConverterHelper.GetChartFromContext(context);

        if (chart != null)
        {
            foreach (ChartArea area in chart.ChartAreas)
            {
                values.Add(area.Name);
            }
        }

        return new StandardValuesCollection(values);
    }

    #endregion
}

/// <summary>
/// Chart data source design-time converter. Displays list of available data sources.
/// </summary>
internal sealed class ChartDataSourceConverter : StringConverter
{
    #region Converter methods

    /// <summary>
    /// Standard values supported - return true
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values supported.</returns>
    public override bool GetStandardValuesSupported(ITypeDescriptorContext context)
    {
        return true;
    }

    /// <summary>
    /// Standard values are not exclusive - return false
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Non exclusive standard values.</returns>
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext context)
    {
        return true;
    }

    /// <summary>
    /// Fill in the list of chart type names.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values collection.</returns>
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
    {
        ArrayList values = [];

        if (context != null && context.Container != null)
        {
            // Loop through all components in the container
            foreach (IComponent comonent in context.Container.Components)
            {
                // Check if component can be a data source
                if (ChartImage.IsValidDataSource(comonent))
                {
                    // Add component name
                    values.Add(comonent.Site.Name);
                }
            }
        }

        // Add "None" data source
        values.Add("(none)");

        return new StandardValuesCollection(values);
    }

    #endregion
}

/// <summary>
/// Series data source members converter.
/// </summary>
internal sealed class SeriesDataSourceMemberConverter : StringConverter
{
    #region Converter methods

    /// <summary>
    /// Standard values supported - return true
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values supported.</returns>
    public override bool GetStandardValuesSupported(ITypeDescriptorContext context)
    {
        return true;
    }

    /// <summary>
    /// Standard values are not exclusive - return false
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Non exclusive standard values.</returns>
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext context)
    {
        return false;
    }

    /// <summary>
    /// Fill in the list of the data source members.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values collection.</returns>
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
    {
        ArrayList values = [];

        Chart chart = ConverterHelper.GetChartFromContext(context);
        object dataSource = null;

        if (chart != null)
        {
            if (chart != null && ChartImage.IsValidDataSource(chart.DataSource))
            {
                dataSource = chart.DataSource;
            }

            // Check if it's Y values member
            bool usedForYValues = false;
            if (context.PropertyDescriptor != null && context.PropertyDescriptor.Name == "YValueMembers")
            {
                usedForYValues = true;
            }

            // Populate list with all members names
            var memberNames = ChartImage.GetDataSourceMemberNames(dataSource, usedForYValues);
            foreach (string name in memberNames)
            {
                values.Add(name);
            }

            values.Add("(none)");
        }

        return new StandardValuesCollection(values);
    }

    #endregion
}

/// <summary>
/// Chart legend name converter. Displays list of available legend names
/// </summary>
internal sealed class SeriesLegendNameConverter : StringConverter
{
    #region Converter methods

    /// <summary>
    /// Standard values supported - return true
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values supported.</returns>
    public override bool GetStandardValuesSupported(ITypeDescriptorContext context)
    {
        return true;
    }

    /// <summary>
    /// Standard values are not exclusive - return false
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Non exclusive standard values.</returns>
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext context)
    {
        return false;
    }

    /// <summary>
    /// Fill in the list of the chart legend for the series.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values collection.</returns>
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
    {
        ArrayList values = [];

        Chart chart = ConverterHelper.GetChartFromContext(context);

        if (chart != null)
        {
            foreach (Legend legend in chart.Legends)
            {
                values.Add(legend.Name);
            }
        }

        return new StandardValuesCollection(values);
    }

    #endregion
}

/// <summary>
/// Chart type converter. Displays list of available chart type names
/// </summary>
internal sealed class ChartTypeConverter : StringConverter
{
    #region Converter methods

    /// <summary>
    /// Standard values supported - return true
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values supported.</returns>
    public override bool GetStandardValuesSupported(ITypeDescriptorContext context)
    {
        return true;
    }

    /// <summary>
    /// Standard values are not exclusive - return false
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Non exclusive standard values.</returns>
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext context)
    {
        return true;
    }

    /// <summary>
    /// Fill in the list of chart type names.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values collection.</returns>
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
    {
        Collections.Generic.List<string> values = [];
        Chart chart = ConverterHelper.GetChartFromContext(context);
        if (chart is not null)
        {
            // Get chart type registry service
            ChartTypeRegistry registry = (ChartTypeRegistry)chart.GetService(typeof(ChartTypeRegistry));
            if (registry is not null)
            {
                // Enumerate all chart types names
                foreach (string n in registry.registeredChartTypes.Keys)
                    values.Add(n);
            }
            else
            {
                throw new InvalidOperationException(SR.ExceptionEditorChartTypeRegistryServiceInaccessible);
            }
        }

        // Sort all values
        values.Sort();
        return new StandardValuesCollection(values);
    }

    #endregion
}


/// <summary>
/// Data series name converter. Displays list of available series names
/// </summary>
internal sealed class SeriesNameConverter : StringConverter
{
    #region Converter methods

    /// <summary>
    /// Standard values supported - return true
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values supported.</returns>
    public override bool GetStandardValuesSupported(ITypeDescriptorContext context)
    {
        return true;
    }

    /// <summary>
    /// Standard values are not exclusive - return false
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Non exclusive standard values.</returns>
    public override bool GetStandardValuesExclusive(ITypeDescriptorContext context)
    {
        return false;
    }

    /// <summary>
    /// Fill in the list of data series names.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values collection.</returns>
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
    {
        DataManager dataManager = null;
        ArrayList values = [];

        if (context != null && context.Instance != null)
        {
            // Call GetService method using reflection
            MethodInfo methodInfo = context.Instance.GetType().GetMethod("GetService");
            if (methodInfo != null)
            {
                object[] parameters = [typeof(DataManager)];
                dataManager = (DataManager)methodInfo.Invoke(context.Instance, parameters);
            }

            // If data manager service was seccesfully retrived
            if (dataManager != null)
            {
                foreach (Series series in dataManager.Series)
                {
                    values.Add(series.Name);
                }
            }
            else
            {
                throw new InvalidOperationException(SR.ExceptionEditorChartTypeRegistryServiceInObjectInaccessible(context.Instance.GetType().ToString()));
            }
        }

        return new StandardValuesCollection(values);
    }

    #endregion
}

/// <summary>
/// Data point properties converter
/// </summary>
internal class NoNameExpandableObjectConverter : ExpandableObjectConverter
{
    #region Converter methods

    /// <summary>
    /// Overrides the ConvertTo method of TypeConverter.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="culture">Culture information.</param>
    /// <param name="value">Value to convert.</param>
    /// <param name="destinationType">Conversion destination type.</param>
    /// <returns>Converted object.</returns>
    public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
    {
        if (context != null && context.Instance != null)
        {
            if (destinationType == typeof(string))
            {
                return string.Empty;
            }
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    #endregion
}

/// <summary>
/// Converter for the array of doubles
/// </summary>
internal sealed class DoubleArrayConverter : ArrayConverter
{
    #region Converter methods

    /// <summary>
    /// Overrides the CanConvertFrom method of TypeConverter.
    /// The ITypeDescriptorContext interface provides the context for the
    /// conversion. Typically this interface is used at design time to 
    /// provide information about the design-time container.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="sourceType">Conversion source type.</param>
    /// <returns>Indicates if conversion is possible.</returns>
    public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType)
    {
        if (sourceType == typeof(string))
        {
            return true;
        }

        return base.CanConvertFrom(context, sourceType);
    }

    /// <summary>
    /// Overrides the ConvertFrom method of TypeConverter.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="culture">Culture information.</param>
    /// <param name="value">Value to convert from.</param>
    /// <returns>Converted object.</returns>
    public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
    {
        bool convertFromDate = false;

        // Try to check if value type is date
        if (context is not null && context.Instance is not null)
        {
            DataPoint dataPoint = (DataPoint)context.Instance;
            if (dataPoint.series is not null && dataPoint.series.IsYValueDateTime())
            {
                convertFromDate = true;
            }
        }

        // Can convert from string where each array element is separated by comma
        if (value is string stringValue)
        {
            ReadOnlySpan<char> remaining = stringValue.AsSpan();
            int count = 1;
            for (int i = 0; i < remaining.Length; i++)
            {
                if (remaining[i] == ',')
                {
                    count++;
                }
            }

            double[] array = new double[count];
            for (int index = 0; index < count; index++)
            {
                int commaIndex = remaining.IndexOf(',');
                ReadOnlySpan<char> token;
                if (commaIndex >= 0)
                {
                    token = remaining[..commaIndex];
                    remaining = remaining[(commaIndex + 1)..];
                }
                else
                {
                    token = remaining;
                    remaining = [];
                }

                // Try to convert from date-time string format
                if (convertFromDate)
                {
                    if (DateTime.TryParse(token, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime valueAsDate) ||
                        DateTime.TryParse(token, CultureInfo.CurrentCulture, DateTimeStyles.None, out valueAsDate))
                    {
                        array[index] = valueAsDate.ToOADate();
                        continue;
                    }
                }

                array[index] = CommonElements.ParseDouble(token);
            }

            return array;
        }

        // Call base class
        return base.ConvertFrom(context, culture, value);
    }

    /// <summary>
    /// Overrides the ConvertTo method of TypeConverter.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="culture">Culture information.</param>
    /// <param name="value">Value to convert.</param>
    /// <param name="destinationType">Conversion destination type.</param>
    /// <returns>Converted object.</returns>
    public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
    {
        bool convertToDate = false;

        // Check if we should convert to date string format
        if (context is not null && context.Instance is not null)
        {
            DataPoint dataPoint = (DataPoint)context.Instance;
            if (dataPoint.series is not null && dataPoint.series.IsYValueDateTime())
            {
                convertToDate = true;
            }
        }

        if (destinationType == typeof(string))
        {
            double[] array = (double[])value;
            if (array is null || array.Length == 0)
            {
                return string.Empty;
            }

            if (!convertToDate)
            {
                if (array.Length == 1)
                {
                    return array[0].ToString(CultureInfo.InvariantCulture);
                }

                return FormatDoubleArray(array);
            }

            StringBuilder dateBuilder = new(array.Length * 20);
            Span<char> dateBuf = stackalloc char[64];
            for (int i = 0; i < array.Length; i++)
            {
                if (i > 0)
                {
                    dateBuilder.Append(',');
                }

                DateTime dt = DateTime.FromOADate(array[i]);
                if (dt.TryFormat(dateBuf, out int written, "g", CultureInfo.InvariantCulture))
                {
                    dateBuilder.Append(dateBuf[..written]);
                }
                else
                {
                    dateBuilder.Append(dt.ToString("g", CultureInfo.InvariantCulture));
                }
            }

            return dateBuilder.ToString();
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    /// <summary>
    /// Formats an array of <see cref="double" /> values as a comma-separated invariant string.
    /// </summary>
    /// <param name="array">Values to format.</param>
    /// <returns>Comma-separated invariant representation.</returns>
    internal static string FormatDoubleArray(double[] array)
    {
        Span<char> stackBuf = stackalloc char[256];
        int pos = 0;
        StringBuilder overflow = null;

        for (int i = 0; i < array.Length; i++)
        {
            if (i > 0)
            {
                if (overflow is not null)
                {
                    overflow.Append(',');
                }
                else if (pos < stackBuf.Length)
                {
                    stackBuf[pos++] = ',';
                }
                else
                {
                    overflow = new StringBuilder(stackBuf.Length * 2);
                    overflow.Append(stackBuf[..pos]);
                    overflow.Append(',');
                }
            }

            if (overflow is null)
            {
                if (array[i].TryFormat(stackBuf[pos..], out int written, default, CultureInfo.InvariantCulture))
                {
                    pos += written;
                    continue;
                }

                overflow = new StringBuilder(Math.Max(stackBuf.Length * 2, array.Length * 16));
                overflow.Append(stackBuf[..pos]);
            }

            if (array[i].TryFormat(stackBuf, out int singleWritten, default, CultureInfo.InvariantCulture))
            {
                overflow.Append(stackBuf[..singleWritten]);
            }
            else
            {
                overflow.Append(array[i].ToString(CultureInfo.InvariantCulture));
            }
        }

        return overflow is not null ? overflow.ToString() : new string(stackBuf[..pos]);
    }

    #endregion
}

/// <summary>
/// Converts data point values to and from date string format
/// </summary>
internal sealed class DataPointValueConverter : DoubleConverter
{
    #region Converter methods

    /// <summary>
    /// Convert values to date string
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="culture">Culture information.</param>
    /// <param name="value">Value to convert.</param>
    /// <param name="destinationType">Conversion destination type.</param>
    /// <returns>Converted object.</returns>
    public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
    {
        if (context != null && context.Instance != null)
        {
            DataPoint dataPoint = (DataPoint)context.Instance;

            if (destinationType == typeof(string) && dataPoint.series.IsXValueDateTime())
            {
                DateTime valueAsSate = DateTime.FromOADate((double)value);
                return valueAsSate.ToString("g", CultureInfo.CurrentCulture);
            }
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    /// <summary>
    /// Convert values from date string.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="culture">Culture information.</param>
    /// <param name="value">Value to convert from.</param>
    /// <returns>Converted object.</returns>
    public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
    {
        if (context != null && context.Instance != null)
        {
            if (value is string stringValue)
            {
                DataPoint dataPoint = (DataPoint)context.Instance;

                if (dataPoint.series.IsXValueDateTime())
                {
                    DateTime valueAsSate = DateTime.Parse(stringValue, CultureInfo.CurrentCulture);
                    return valueAsSate.ToOADate();
                }
            }
        }

        return base.ConvertFrom(context, culture, value);
    }

    #endregion
}

/// <summary>
/// Removes the String type for Y axes
/// </summary>
internal sealed class SeriesYValueTypeConverter : EnumConverter
{
    #region Converter methods

    /// <summary>
    /// Public constructor
    /// </summary>
    /// <param name="type">Enumeration type.</param>
    public SeriesYValueTypeConverter(Type type) : base(type)
    {
    }

    /// <summary>
    /// Fill in the list of data series names.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <returns>Standard values collection.</returns>
    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
    {
        ArrayList values = [];

        // Call base class
        StandardValuesCollection val = base.GetStandardValues(context);

        // Remove string type
        foreach (object o in val)
        {
            if (o.ToString() != "String")
            {

                values.Add(o);
            }
        }

        return new StandardValuesCollection(values);
    }

    #endregion
}

/// <summary>
/// Data point properties converter
/// </summary>
internal sealed class ColorArrayConverter : TypeConverter
{
    #region Converter methods

    /// <summary>
    /// This method overrides CanConvertTo from TypeConverter. This is called when someone
    /// wants to convert an instance of object to another type.  Here,
    /// only conversion to an InstanceDescriptor is supported.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="destinationType">Destination type.</param>
    /// <returns>True if object can be converted.</returns>
    public override bool CanConvertTo(ITypeDescriptorContext context, Type destinationType)
    {
        if (destinationType == typeof(string))
        {
            return true;
        }

        // Always call the base to see if it can perform the conversion.
        return base.CanConvertTo(context, destinationType);
    }

    /// <summary>
    /// Overrides the CanConvertFrom method of TypeConverter.
    /// The ITypeDescriptorContext interface provides the context for the
    /// conversion. Typically this interface is used at design time to 
    /// provide information about the design-time container.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="sourceType">Conversion source type.</param>
    /// <returns>Indicates if conversion is possible.</returns>
    public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType)
    {
        if (sourceType == typeof(string))
        {
            return true;
        }

        return base.CanConvertFrom(context, sourceType);
    }

    /// <summary>
    /// Overrides the ConvertTo method of TypeConverter.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="culture">Culture information.</param>
    /// <param name="value">Value to convert.</param>
    /// <param name="destinationType">Conversion destination type.</param>
    /// <returns>Converted object.</returns>
    public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
    {
        if (destinationType == typeof(string))
        {
            return ColorArrayToString(value as Color[]);
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    /// <summary>
    /// Overrides the ConvertFrom method of TypeConverter.
    /// </summary>
    /// <param name="context">Descriptor context.</param>
    /// <param name="culture">Culture information.</param>
    /// <param name="value">Value to convert from.</param>
    /// <returns>Converted object.</returns>
    public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
    {
        // Can convert from string where each array element is separated by comma
        if (value is string stringValue)
        {
            return StringToColorArray(stringValue);
        }

        // Call base class
        return base.ConvertFrom(context, culture, value);
    }

    private static readonly ColorConverter s_colorConverter = new();

    /// <summary>
    /// Converts array of colors into string.
    /// </summary>
    /// <param name="colors">Colors array.</param>
    /// <returns>Result string.</returns>
    public static string ColorArrayToString(Color[] colors)
    {
        if (colors is not null && colors.Length > 0)
        {
            StringBuilder sb = new(colors.Length * 16);
            Span<char> argbBuf = stackalloc char[24];
            for (int i = 0; i < colors.Length; i++)
            {
                if (sb.Length > 0)
                {
                    sb.Append("; ");
                }

                Color color = colors[i];
                if (color.IsEmpty)
                {
                    continue;
                }

                if (color.IsNamedColor)
                {
                    sb.Append(color.Name);
                }
                else
                {
                    int written = FormatArgbColor(color, argbBuf);
                    sb.Append(argbBuf[..written]);
                }
            }

            return sb.ToString();
        }

        return string.Empty;
    }

    /// <summary>
    /// Formats a non-named <see cref="Color" /> as <c>"R, G, B"</c> or <c>"A, R, G, B"</c> into the destination span.
    /// </summary>
    /// <param name="color">Color to format.</param>
    /// <param name="destination">Destination buffer with at least 20 characters.</param>
    /// <returns>Number of characters written.</returns>
    internal static int FormatArgbColor(Color color, Span<char> destination)
    {
        int pos = 0;
        if (color.A != 255)
        {
            color.A.TryFormat(destination[pos..], out int w, default, CultureInfo.InvariantCulture);
            pos += w;
            destination[pos++] = ',';
            destination[pos++] = ' ';
        }

        color.R.TryFormat(destination[pos..], out int wr, default, CultureInfo.InvariantCulture);
        pos += wr;
        destination[pos++] = ',';
        destination[pos++] = ' ';

        color.G.TryFormat(destination[pos..], out int wg, default, CultureInfo.InvariantCulture);
        pos += wg;
        destination[pos++] = ',';
        destination[pos++] = ' ';

        color.B.TryFormat(destination[pos..], out int wb, default, CultureInfo.InvariantCulture);
        pos += wb;
        return pos;
    }

    /// <summary>
    /// Converts string into array of colors.
    /// </summary>
    /// <param name="colorNames">String data.</param>
    /// <returns>Array of colors.</returns>
    public static Color[] StringToColorArray(string colorNames)
    {
        if (string.IsNullOrEmpty(colorNames))
        {
            return [];
        }

        ReadOnlySpan<char> remaining = colorNames.AsSpan();
        int count = 1;
        for (int i = 0; i < remaining.Length; i++)
        {
            if (remaining[i] == ';')
            {
                count++;
            }
        }

        Color[] array = new Color[count];
        for (int index = 0; index < count; index++)
        {
            int semiIndex = remaining.IndexOf(';');
            ReadOnlySpan<char> token;
            if (semiIndex >= 0)
            {
                token = remaining[..semiIndex];
                remaining = remaining[(semiIndex + 1)..];
            }
            else
            {
                token = remaining;
                remaining = [];
            }

            if (TryParseArgbColor(token, out Color parsed))
            {
                array[index] = parsed;
            }
            else
            {
                array[index] = (Color)s_colorConverter.ConvertFromInvariantString(token.ToString());
            }
        }

        return array;
    }

    /// <summary>
    /// Attempts to parse an <c>"R, G, B"</c> or <c>"A, R, G, B"</c> color span without string allocations.
    /// </summary>
    private static bool TryParseArgbColor(ReadOnlySpan<char> token, out Color color)
    {
        ReadOnlySpan<char> trimmed = token.Trim();
        int c1 = trimmed.IndexOf(',');
        if (c1 < 0)
        {
            color = default;
            return false;
        }

        ReadOnlySpan<char> p1 = trimmed[..c1].Trim();
        ReadOnlySpan<char> rest = trimmed[(c1 + 1)..];
        int c2 = rest.IndexOf(',');
        if (c2 < 0)
        {
            color = default;
            return false;
        }

        ReadOnlySpan<char> p2 = rest[..c2].Trim();
        rest = rest[(c2 + 1)..];
        int c3 = rest.IndexOf(',');
        if (c3 < 0)
        {
            if (byte.TryParse(p1, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte r) &&
                byte.TryParse(p2, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte g) &&
                byte.TryParse(rest.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out byte b))
            {
                color = Color.FromArgb(r, g, b);
                return true;
            }

            color = default;
            return false;
        }

        ReadOnlySpan<char> p3 = rest[..c3].Trim();
        ReadOnlySpan<char> p4 = rest[(c3 + 1)..].Trim();
        if (p4.IndexOf(',') < 0 &&
            byte.TryParse(p1, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte a) &&
            byte.TryParse(p2, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte r2) &&
            byte.TryParse(p3, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte g2) &&
            byte.TryParse(p4, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte b2))
        {
            color = Color.FromArgb(a, r2, g2, b2);
            return true;
        }

        color = default;
        return false;
    }

    #endregion
}

/// <summary>
/// Provides a set of helper methods used by converters
/// </summary>
internal static class ConverterHelper
{

    #region Static
    /// <summary>
    /// Gets the chart from context.
    /// </summary>
    /// <param name="context">The context.</param>
    public static Chart GetChartFromContext(ITypeDescriptorContext context)
    {
        if (context is null)
            return null;

        return GetChartFromContextInstance(context.Instance);
    }

    /// <summary>
    /// Gets the chart from context.
    /// </summary>
    /// <param name="instance">The instance.</param>
    /// <returns></returns>
    public static Chart GetChartFromContextInstance(object instance)
    {
        if (instance is null)
            return null;


        if (instance is IChartElement element && element.Common is not null)
            return element.Common.Chart;

        if (instance is IList list && list.Count > 0)
        {
            element = list[0] as IChartElement;
            if (element.Common is not null)
                return element.Common.Chart;
        }

        if (instance is Chart chart)
            return chart;

        if (instance is IServiceProvider provider)
            return provider.GetService(typeof(Chart)) as Chart;

        return null;
    }
    #endregion
}


