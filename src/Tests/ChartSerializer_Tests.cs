using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms.DataVisualization.Charting;
using System.Xml;

using Xunit;

namespace Tests;

[Collection("ChartTests")]
public sealed class ChartSerializer_Tests
{
    private sealed class DerivedChart : Chart
    {
        [DefaultValue("")]
        public string CustomChartTag { get; set; } = string.Empty;
    }

    private sealed class DerivedDataPoint : DataPoint
    {
    }

    private static Bitmap CreatePngBackedBitmap()
    {
        using Bitmap raw = new(2, 2);
        raw.SetPixel(0, 0, Color.Red);
        raw.SetPixel(1, 1, Color.Blue);

        MemoryStream ms = new();
        raw.Save(ms, ImageFormat.Png);
        ms.Position = 0;
        return new Bitmap(ms);
    }

    private static Chart CreateRichChart(int extraPoints = 5, bool includeImage = true)
    {
        Chart chart = new()
        {
            Size = new Size(640, 480),
            BackColor = Color.AliceBlue,
            BackGradientStyle = GradientStyle.TopBottom,
            BackSecondaryColor = Color.LightSteelBlue,
            Palette = ChartColorPalette.None,
            PaletteCustomColors = [Color.Red, Color.Green, Color.Blue],
            BorderlineColor = Color.Navy,
            BorderlineWidth = 2,
            AntiAliasing = AntiAliasingStyles.Text,
            // Base Control properties that must be excluded by IsChartBaseProperty
            Text = "IgnoredControlText",
            TabIndex = 42,
            Tag = "IgnoredControlTag"
        };

        ChartArea area1 = new("Area1")
        {
            BackColor = Color.Ivory
        };
        area1.Position.Auto = false;
        area1.Position.X = 5f;
        area1.Position.Y = 5f;
        area1.Position.Width = 90f;
        area1.Position.Height = 85f;
        area1.AxisX.Minimum = 0d;
        area1.AxisX.Maximum = 50d;
        area1.AxisX.Interval = 5d;
        area1.AxisX.Title = "X Axis";
        area1.AxisX.MajorGrid.LineColor = Color.Gray;
        area1.AxisX.MajorGrid.Interval = 10d;
        area1.AxisY.Maximum = 200d;
        area1.AxisY.StripLines.Add(new StripLine
        {
            IntervalOffset = 10d,
            StripWidth = 5d,
            BackColor = Color.Yellow
        });
        area1.Area3DStyle.Enable3D = true;
        area1.Area3DStyle.Inclination = 25;
        chart.ChartAreas.Add(area1);

        // Area2 keeps Position.Auto == true to exercise ShouldSerializePosition() == false
        ChartArea area2 = new("Area2")
        {
            BackColor = Color.MintCream
        };
        chart.ChartAreas.Add(area2);

        Title title1 = new("Main Title")
        {
            Name = "Title1",
            ForeColor = Color.DarkBlue,
            Font = new Font("Arial", 12f, FontStyle.Bold, GraphicsUnit.Point, 204, true)
        };
        chart.Titles.Add(title1);

        Legend legend1 = new("Legend1")
        {
            Docking = Docking.Bottom,
            Title = "Legend Title"
        };
        LegendCellColumn column1 = new()
        {
            Name = "Col1",
            ColumnType = LegendCellColumnType.Text,
            Text = "#LEGENDTEXT",
            Margins = new Margins(10, 20, 30, 40)
        };
        legend1.CellColumns.Add(column1);
        legend1.CustomItems.Add(Color.Purple, "CustomItem1");
        chart.Legends.Add(legend1);

        TextAnnotation textAnnotation = new()
        {
            Name = "Ann1",
            Text = "Note",
            X = 10d,
            Y = 20d
        };
        RectangleAnnotation rectAnnotation = new()
        {
            Name = "Ann2",
            Text = "Box",
            BackColor = Color.Beige,
            Width = 15d,
            Height = 10d
        };
        chart.Annotations.Add(textAnnotation);
        chart.Annotations.Add(rectAnnotation);

        if (includeImage)
        {
            chart.Images.Add(new NamedImage("Img1", CreatePngBackedBitmap()));
        }

        Series series1 = new("Series1")
        {
            ChartArea = "Area1",
            ChartType = SeriesChartType.Line,
            YValuesPerPoint = 2,
            Color = Color.Crimson,
            BorderWidth = 3,
            MarkerStyle = MarkerStyle.Circle,
            MarkerSize = 8
        };
        series1.SetCustomProperty("CustomA", "ValA");

        DataPoint pt0 = new();
        pt0.XValue = 0d;
        pt0.YValues = [1.5d, 2.5d];
        series1.Points.Add(pt0);

        DataPoint pt1 = new()
        {
            XValue = 2.5d,
            YValues = [10.25d, 20.75d],
            Color = Color.DarkGreen,
            Label = "Pt1",
            AxisLabel = "Cat1",
            BorderWidth = 4,
            MarkerStyle = MarkerStyle.Diamond,
            MarkerColor = Color.Gold,
            ToolTip = "Tip1",
            LabelAngle = 45
        };
        pt1.SetCustomProperty("PtProp", "123");
        series1.Points.Add(pt1);

        DataPoint ptEmpty = new()
        {
            XValue = 3d,
            YValues = [0d, 0d],
            IsEmpty = true
        };
        series1.Points.Add(ptEmpty);

        for (int i = 0; i < extraPoints; i++)
        {
            DataPoint pt = new()
            {
                XValue = 4d + i,
                YValues = [i * 1.25d, i * 2.5d]
            };
            series1.Points.Add(pt);
        }

        chart.Series.Add(series1);

        Series series2 = new("Series2")
        {
            ChartArea = "Area2",
            ChartType = SeriesChartType.Column,
            YValuesPerPoint = 1
        };
        series2.Points.AddXY(1d, 42.5d);
        chart.Series.Add(series2);

        return chart;
    }

    private static string SaveToXmlString(Chart chart)
    {
        using StringWriter writer = new();
        chart.Serializer.Save(writer);
        return writer.ToString();
    }

    private static void LoadFromXmlString(Chart chart, string xml)
    {
        using StringReader reader = new(xml);
        chart.Serializer.Load(reader);
    }

    private static byte[] SaveToBinaryBytes(Chart chart)
    {
        chart.Serializer.Format = SerializationFormat.Binary;
        using MemoryStream stream = new();
        chart.Serializer.Save(stream);
        return stream.ToArray();
    }

    private static void LoadFromBinaryBytes(Chart chart, byte[] data)
    {
        chart.Serializer.Format = SerializationFormat.Binary;
        using MemoryStream stream = new(data);
        chart.Serializer.Load(stream);
    }

    private static void AssertColorEqual(Color expected, Color actual, bool isBinary)
    {
        if (isBinary)
        {
            Assert.Equal(expected.ToArgb(), actual.ToArgb());
        }
        else
        {
            Assert.Equal(expected, actual);
        }
    }

    private static void AssertRichChartMatches(Chart loaded, int expectedSeries1Points, bool expectImage, bool isBinary)
    {
        Assert.Equal(new Size(640, 480), loaded.Size);
        AssertColorEqual(Color.AliceBlue, loaded.BackColor, isBinary);
        Assert.Equal(GradientStyle.TopBottom, loaded.BackGradientStyle);
        AssertColorEqual(Color.LightSteelBlue, loaded.BackSecondaryColor, isBinary);
        Assert.Equal(ChartColorPalette.None, loaded.Palette);
        Assert.Equal(3, loaded.PaletteCustomColors.Length);
        AssertColorEqual(Color.Red, loaded.PaletteCustomColors[0], isBinary);
        AssertColorEqual(Color.Green, loaded.PaletteCustomColors[1], isBinary);
        AssertColorEqual(Color.Blue, loaded.PaletteCustomColors[2], isBinary);
        AssertColorEqual(Color.Navy, loaded.BorderlineColor, isBinary);
        Assert.Equal(2, loaded.BorderlineWidth);
        Assert.Equal(AntiAliasingStyles.Text, loaded.AntiAliasing);

        // Base Control properties must not be serialized or restored
        Assert.NotEqual("IgnoredControlText", loaded.Text);
        Assert.NotEqual(42, loaded.TabIndex);
        Assert.Null(loaded.Tag);

        Assert.Equal(2, loaded.ChartAreas.Count);
        ChartArea area1 = loaded.ChartAreas["Area1"];
        AssertColorEqual(Color.Ivory, area1.BackColor, isBinary);
        Assert.False(area1.Position.Auto);
        Assert.Equal(5f, area1.Position.X);
        Assert.Equal(5f, area1.Position.Y);
        Assert.Equal(90f, area1.Position.Width);
        Assert.Equal(85f, area1.Position.Height);
        Assert.Equal(0d, area1.AxisX.Minimum);
        Assert.Equal(50d, area1.AxisX.Maximum);
        Assert.Equal(5d, area1.AxisX.Interval);
        Assert.Equal("X Axis", area1.AxisX.Title);
        AssertColorEqual(Color.Gray, area1.AxisX.MajorGrid.LineColor, isBinary);
        Assert.Equal(10d, area1.AxisX.MajorGrid.Interval);
        Assert.True(double.IsNaN(area1.AxisY.Minimum));
        Assert.Equal(200d, area1.AxisY.Maximum);
        Assert.Single(area1.AxisY.StripLines);
        Assert.Equal(10d, area1.AxisY.StripLines[0].IntervalOffset);
        Assert.Equal(5d, area1.AxisY.StripLines[0].StripWidth);
        AssertColorEqual(Color.Yellow, area1.AxisY.StripLines[0].BackColor, isBinary);
        Assert.True(area1.Area3DStyle.Enable3D);
        Assert.Equal(25, area1.Area3DStyle.Inclination);

        ChartArea area2 = loaded.ChartAreas["Area2"];
        AssertColorEqual(Color.MintCream, area2.BackColor, isBinary);
        Assert.True(area2.Position.Auto);

        Assert.Single(loaded.Titles);
        Title title1 = loaded.Titles["Title1"];
        Assert.Equal("Main Title", title1.Text);
        AssertColorEqual(Color.DarkBlue, title1.ForeColor, isBinary);
        Assert.Equal("Arial", title1.Font.Name);
        Assert.Equal(12f, title1.Font.SizeInPoints);
        Assert.Equal(FontStyle.Bold, title1.Font.Style);
        Assert.Equal((byte)204, title1.Font.GdiCharSet);
        Assert.True(title1.Font.GdiVerticalFont);

        Assert.Single(loaded.Legends);
        Legend legend1 = loaded.Legends["Legend1"];
        Assert.Equal(Docking.Bottom, legend1.Docking);
        Assert.Equal("Legend Title", legend1.Title);
        Assert.Single(legend1.CellColumns);
        LegendCellColumn col1 = legend1.CellColumns["Col1"];
        Assert.Equal(new Margins(10, 20, 30, 40), col1.Margins);
        Assert.Single(legend1.CustomItems);
        Assert.Equal("CustomItem1", legend1.CustomItems[0].Name);
        AssertColorEqual(Color.Purple, legend1.CustomItems[0].Color, isBinary);

        Assert.Equal(2, loaded.Annotations.Count);
        TextAnnotation ann1 = Assert.IsType<TextAnnotation>(loaded.Annotations["Ann1"]);
        Assert.Equal("Note", ann1.Text);
        Assert.Equal(10d, ann1.X);
        Assert.Equal(20d, ann1.Y);
        RectangleAnnotation ann2 = Assert.IsType<RectangleAnnotation>(loaded.Annotations["Ann2"]);
        Assert.Equal("Box", ann2.Text);
        AssertColorEqual(Color.Beige, ann2.BackColor, isBinary);
        Assert.Equal(15d, ann2.Width);
        Assert.Equal(10d, ann2.Height);

        if (expectImage)
        {
            Assert.Single(loaded.Images);
            NamedImage img = loaded.Images["Img1"];
            Bitmap bmp = Assert.IsType<Bitmap>(img.Image);
            Assert.Equal(2, bmp.Width);
            Assert.Equal(2, bmp.Height);
            Assert.Equal(Color.Red.ToArgb(), bmp.GetPixel(0, 0).ToArgb());
            Assert.Equal(Color.Blue.ToArgb(), bmp.GetPixel(1, 1).ToArgb());
        }

        Assert.Equal(2, loaded.Series.Count);
        Series s1 = loaded.Series["Series1"];
        Assert.Equal("Area1", s1.ChartArea);
        Assert.Equal(SeriesChartType.Line, s1.ChartType);
        Assert.Equal(2, s1.YValuesPerPoint);
        AssertColorEqual(Color.Crimson, s1.Color, isBinary);
        Assert.Equal(3, s1.BorderWidth);
        Assert.Equal(MarkerStyle.Circle, s1.MarkerStyle);
        Assert.Equal(8, s1.MarkerSize);
        Assert.Equal("ValA", s1.GetCustomProperty("CustomA"));
        Assert.Equal(expectedSeries1Points, s1.Points.Count);

        Assert.Equal(0d, s1.Points[0].XValue);
        Assert.Equal([1.5d, 2.5d], s1.Points[0].YValues);

        DataPoint pt1 = s1.Points[1];
        Assert.Equal(2.5d, pt1.XValue);
        Assert.Equal([10.25d, 20.75d], pt1.YValues);
        AssertColorEqual(Color.DarkGreen, pt1.Color, isBinary);
        Assert.Equal("Pt1", pt1.Label);
        Assert.Equal("Cat1", pt1.AxisLabel);
        Assert.Equal(4, pt1.BorderWidth);
        Assert.Equal(MarkerStyle.Diamond, pt1.MarkerStyle);
        AssertColorEqual(Color.Gold, pt1.MarkerColor, isBinary);
        Assert.Equal("Tip1", pt1.ToolTip);
        Assert.Equal(45, pt1.LabelAngle);
        Assert.Equal("123", pt1.GetCustomProperty("PtProp"));

        Assert.True(s1.Points[2].IsEmpty);
        Assert.Equal(3d, s1.Points[2].XValue);

        Series s2 = loaded.Series["Series2"];
        Assert.Equal("Area2", s2.ChartArea);
        Assert.Equal(SeriesChartType.Column, s2.ChartType);
        Assert.Single(s2.Points);
        Assert.Equal(1d, s2.Points[0].XValue);
        Assert.Equal([42.5d], s2.Points[0].YValues);
    }

    [Fact]
    public void Xml_SaveAndLoad_RoundTrip_PreservesRichChartAndProducesIdenticalXml()
    {
        using Chart source = CreateRichChart(extraPoints: 5, includeImage: true);
        string xml1 = SaveToXmlString(source);

        XmlDocument doc = new();
        doc.LoadXml(xml1);
        XmlElement root = doc.DocumentElement!;
        Assert.Equal("Chart", root.Name);

        // Hidden and base Control properties must not be present
        Assert.Null(root.Attributes["Text"]);
        Assert.Null(root.Attributes["TabIndex"]);
        Assert.Null(root.Attributes["Tag"]);
        Assert.Null(root.Attributes["Font"]);
        Assert.Null(root.SelectSingleNode("Serializer"));
        Assert.Null(root.SelectSingleNode("DataSource"));

        // Collection serialized as attribute (SerializationVisibility.Attribute)
        Assert.Equal("Red; Green; Blue", root.Attributes["PaletteCustomColors"]?.Value);
        Assert.Equal("640, 480", root.Attributes["Size"]?.Value);

        // ShouldSerializePosition: present for Area1, omitted for Area2
        Assert.NotNull(root.SelectSingleNode("ChartAreas/ChartArea[@Name='Area1']/Position"));
        Assert.Null(root.SelectSingleNode("ChartAreas/ChartArea[@Name='Area2']/Position"));

        // ShouldSerializeMargins: present as attribute on LegendCellColumn
        XmlNode? colNode = root.SelectSingleNode("Legends/Legend[@Name='Legend1']/CellColumns/LegendCellColumn[@Name='Col1']");
        Assert.NotNull(colNode);
        Assert.Equal("10, 20, 30, 40", colNode!.Attributes?["Margins"]?.Value);

        // DataPoint attributes
        XmlNodeList? points = root.SelectNodes("Series/Series[@Name='Series1']/Points/DataPoint");
        Assert.NotNull(points);
        Assert.Equal(8, points!.Count);
        Assert.Null(points[0]!.Attributes?["XValue"]);
        Assert.Equal("1.5,2.5", points[0]!.Attributes?["YValues"]?.Value);
        Assert.Equal("2.5", points[1]!.Attributes?["XValue"]?.Value);
        Assert.Equal("True", points[2]!.Attributes?["IsEmpty"]?.Value);

        using Chart loaded = new();
        LoadFromXmlString(loaded, xml1);
        AssertRichChartMatches(loaded, expectedSeries1Points: 8, expectImage: true, isBinary: false);

        // Without image, first and second saves are byte-for-byte identical
        using Chart sourceNoImg = CreateRichChart(extraPoints: 5, includeImage: false);
        string noImgXml1 = SaveToXmlString(sourceNoImg);
        using Chart loadedNoImg = new();
        LoadFromXmlString(loadedNoImg, noImgXml1);
        Assert.Equal(noImgXml1, SaveToXmlString(loadedNoImg));
    }

    [Fact]
    public void Binary_SaveAndLoad_RoundTrip_PreservesRichChartAndProducesIdenticalBytes()
    {
        using Chart source = CreateRichChart(extraPoints: 5, includeImage: false);
        byte[] bytes1 = SaveToBinaryBytes(source);

        using Chart loaded = new();
        LoadFromBinaryBytes(loaded, bytes1);
        AssertRichChartMatches(loaded, expectedSeries1Points: 8, expectImage: false, isBinary: true);

        byte[] bytes2 = SaveToBinaryBytes(loaded);
        Assert.Equal(bytes1, bytes2);

        // Also verify NamedImage round-trip in Binary format
        using Chart sourceWithImg = CreateRichChart(extraPoints: 1, includeImage: true);
        byte[] imgBytes = SaveToBinaryBytes(sourceWithImg);
        using Chart loadedWithImg = new();
        LoadFromBinaryBytes(loadedWithImg, imgBytes);
        AssertRichChartMatches(loadedWithImg, expectedSeries1Points: 4, expectImage: true, isBinary: true);
    }

    [Fact]
    public void Xml_HiddenVisibility_DefaultValues_AndShouldSerializeFalse_AreOmitted()
    {
        using Chart chart = new();
        ChartArea area = new("DefaultArea");
        chart.ChartAreas.Add(area);
        Series series = new("S1");
        series.Points.AddXY(0d, 5d);
        chart.Series.Add(series);

        string xml = SaveToXmlString(chart);
        XmlDocument doc = new();
        doc.LoadXml(xml);
        XmlElement root = doc.DocumentElement!;

        // Default Size (300, 300) and empty PaletteCustomColors (ShouldSerializePaletteCustomColors == false) must be omitted
        Assert.Null(root.Attributes["Size"]);
        Assert.Null(root.Attributes["PaletteCustomColors"]);
        Assert.Null(root.Attributes["BackColor"]);

        // MajorGrid has default values (ShouldSerializeInterval == false)
        Assert.Null(root.SelectSingleNode("ChartAreas/ChartArea/AxisX/MajorGrid"));
        Assert.Null(root.SelectSingleNode("ChartAreas/ChartArea/Position"));

        // Hidden properties on Series and DataPoint must be omitted
        Assert.Null(root.SelectSingleNode("Series/Series/Chart"));
        Assert.Null(root.SelectSingleNode("Series/Series/CustomPropertiesExtended"));
    }

    [Fact]
    public void Xml_ContentFilters_DataAppearanceAndCustomWildcards_WorkAsExpected()
    {
        using Chart source = CreateRichChart(extraPoints: 2, includeImage: false);

        // Data only
        source.Serializer.Content = SerializationContents.Data;
        string dataXml = SaveToXmlString(source);
        XmlDocument dataDoc = new();
        dataDoc.LoadXml(dataXml);
        Assert.Null(dataDoc.DocumentElement!.SelectSingleNode("ChartAreas"));
        Assert.Null(dataDoc.DocumentElement.Attributes["BackColor"]);
        Assert.Equal(5, dataDoc.SelectNodes("//Series[@Name='Series1']/Points/DataPoint")!.Count);

        // Appearance only
        source.Serializer.Content = SerializationContents.Appearance;
        string appearanceXml = SaveToXmlString(source);
        XmlDocument appearanceDoc = new();
        appearanceDoc.LoadXml(appearanceXml);
        Assert.Equal("AliceBlue", appearanceDoc.DocumentElement!.Attributes["BackColor"]?.Value);
        Assert.Equal(0, appearanceDoc.SelectNodes("//DataPoint")!.Count);

        // Custom SerializableContent + NonSerializableContent with mask priority:
        // "*.*" (score 2) vs "*.BackColor" (score 4) excludes BackColor everywhere,
        // while "Chart.*" (score 4) vs "*.BackColor" (score 4) keeps Chart.BackColor,
        // and "Chart.BackColor" (score 6) excludes it.
        source.Serializer.Content = SerializationContents.All;
        source.Serializer.SerializableContent = "*.*";
        source.Serializer.NonSerializableContent = "*.BackColor";
        string customXml = SaveToXmlString(source);
        XmlDocument customDoc = new();
        customDoc.LoadXml(customXml);
        Assert.Null(customDoc.DocumentElement!.Attributes["BackColor"]);
        Assert.Null(customDoc.SelectSingleNode("//ChartArea[@Name='Area1']/@BackColor"));
        Assert.Equal("640, 480", customDoc.DocumentElement.Attributes["Size"]?.Value);

        source.Serializer.SerializableContent = "Chart.*, ChartArea.*";
        source.Serializer.NonSerializableContent = "ChartArea.BackColor, *.BackColor";
        string priorityXml = SaveToXmlString(source);
        XmlDocument priorityDoc = new();
        priorityDoc.LoadXml(priorityXml);
        Assert.Equal("AliceBlue", priorityDoc.DocumentElement!.Attributes["BackColor"]?.Value);
        Assert.Null(priorityDoc.SelectSingleNode("//ChartArea[@Name='Area1']/@BackColor"));
    }

    [Fact]
    public void Xml_TemplateMode_AppliesSingleAndMultipleTemplatesCorrectly()
    {
        // Single item template -> _Template_="All"
        using Chart singleTemplateSource = new();
        Series ts = new("TemplateSeries") { Color = Color.Orange, BorderWidth = 5 };
        singleTemplateSource.Series.Add(ts);
        singleTemplateSource.Serializer.IsTemplateMode = true;
        string singleTemplateXml = SaveToXmlString(singleTemplateSource);

        XmlDocument singleDoc = new();
        singleDoc.LoadXml(singleTemplateXml);
        XmlNode? singleSeriesNode = singleDoc.SelectSingleNode("//Series/Series");
        Assert.NotNull(singleSeriesNode);
        Assert.Equal("All", singleSeriesNode!.Attributes?["_Template_"]?.Value);
        Assert.Null(singleSeriesNode.Attributes?["Name"]);

        using Chart target1 = new();
        target1.Series.Add(new Series("KeepA"));
        target1.Series.Add(new Series("KeepB"));
        target1.Serializer.IsTemplateMode = true;
        target1.Serializer.IsResetWhenLoading = false;
        LoadFromXmlString(target1, singleTemplateXml);

        Assert.Equal("KeepA", target1.Series[0].Name);
        Assert.Equal("KeepB", target1.Series[1].Name);
        Assert.Equal(Color.Orange, target1.Series[0].Color);
        Assert.Equal(Color.Orange, target1.Series[1].Color);
        Assert.Equal(5, target1.Series[0].BorderWidth);
        Assert.Equal(5, target1.Series[1].BorderWidth);

        // Multiple items template -> _Template_="0", "1" cycled across 3 target series
        using Chart multiTemplateSource = new();
        multiTemplateSource.Series.Add(new Series("T0") { Color = Color.Red });
        multiTemplateSource.Series.Add(new Series("T1") { Color = Color.Blue });
        multiTemplateSource.Serializer.IsTemplateMode = true;
        string multiTemplateXml = SaveToXmlString(multiTemplateSource);

        using Chart target2 = new();
        target2.Series.Add(new Series("S0"));
        target2.Series.Add(new Series("S1"));
        target2.Series.Add(new Series("S2"));
        target2.Serializer.IsTemplateMode = true;
        target2.Serializer.IsResetWhenLoading = false;
        LoadFromXmlString(target2, multiTemplateXml);

        Assert.Equal(Color.Red, target2.Series[0].Color);
        Assert.Equal(Color.Blue, target2.Series[1].Color);
        Assert.Equal(Color.Red, target2.Series[2].Color);
    }

    [Fact]
    public void Reset_ResetsPropertiesAndCollections_AndRespectsFilters()
    {
        using Chart chart = CreateRichChart(extraPoints: 2, includeImage: false);
        chart.Serializer.NonSerializableContent = "Chart.BackColor";
        chart.Serializer.Reset();

        // Excluded by NonSerializableContent -> preserved
        Assert.Equal(Color.AliceBlue, chart.BackColor);

        // Base Control properties -> preserved
        Assert.Equal("IgnoredControlText", chart.Text);
        Assert.Equal(42, chart.TabIndex);

        // DefaultValue and ResetXxx properties -> reset
        Assert.Equal(new Size(300, 300), chart.Size);
        Assert.Empty(chart.PaletteCustomColors);
        Assert.Equal(GradientStyle.None, chart.BackGradientStyle);
        Assert.Empty(chart.Series);
        Assert.Empty(chart.ChartAreas);
        Assert.Empty(chart.Titles);
        Assert.Empty(chart.Legends);
        Assert.Empty(chart.Annotations);
    }

    [Fact]
    public void Xml_IsResetWhenLoading_False_PreservesExistingProperties()
    {
        using Chart source = new() { BorderlineWidth = 4 };
        string xml = SaveToXmlString(source);

        using Chart target = new() { BackColor = Color.Coral, BorderlineWidth = 1 };
        target.Serializer.IsResetWhenLoading = false;
        LoadFromXmlString(target, xml);

        Assert.Equal(Color.Coral, target.BackColor);
        Assert.Equal(4, target.BorderlineWidth);
    }

    [Fact]
    public void Xml_UnknownAttributeAndElement_RespectsIsUnknownAttributeIgnored()
    {
        const string xmlWithUnknownAttr = "<Chart UnknownAttr=\"123\" BackColor=\"Red\" />";
        const string xmlWithUnknownElement = "<Chart BackColor=\"Red\"><UnknownChild /></Chart>";

        using Chart strictChart = new();
        strictChart.Serializer.IsUnknownAttributeIgnored = false;
        Assert.Throws<InvalidOperationException>(() => LoadFromXmlString(strictChart, xmlWithUnknownAttr));
        Assert.Throws<InvalidOperationException>(() => LoadFromXmlString(strictChart, xmlWithUnknownElement));

        using Chart lenientChart = new();
        lenientChart.Serializer.IsUnknownAttributeIgnored = true;
        LoadFromXmlString(lenientChart, xmlWithUnknownAttr);
        Assert.Equal(Color.Red, lenientChart.BackColor);

        LoadFromXmlString(lenientChart, xmlWithUnknownElement);
        Assert.Equal(Color.Red, lenientChart.BackColor);
    }

    [Fact]
    public void DerivedChart_SerializesOwnProperty_AndSkipsBaseControlProperties()
    {
        using DerivedChart source = new()
        {
            CustomChartTag = "MyDerivedValue",
            BackColor = Color.Beige,
            Text = "BaseControlText",
            TabIndex = 7
        };

        string xml = SaveToXmlString(source);
        XmlDocument doc = new();
        doc.LoadXml(xml);
        Assert.Equal("MyDerivedValue", doc.DocumentElement!.Attributes["CustomChartTag"]?.Value);
        Assert.Null(doc.DocumentElement.Attributes["Text"]);
        Assert.Null(doc.DocumentElement.Attributes["TabIndex"]);

        using DerivedChart loadedXml = new();
        LoadFromXmlString(loadedXml, xml);
        Assert.Equal("MyDerivedValue", loadedXml.CustomChartTag);
        Assert.Equal(Color.Beige, loadedXml.BackColor);
        Assert.NotEqual("BaseControlText", loadedXml.Text);

        byte[] binary = SaveToBinaryBytes(source);
        using DerivedChart loadedBin = new();
        LoadFromBinaryBytes(loadedBin, binary);
        Assert.Equal("MyDerivedValue", loadedBin.CustomChartTag);
        Assert.Equal(Color.Beige.ToArgb(), loadedBin.BackColor.ToArgb());
        Assert.NotEqual("BaseControlText", loadedBin.Text);
    }

    [Fact]
    public void Xml_Save_AllFourOverloads_MatchFormatAndRoundTrip()
    {
        using Chart source = CreateRichChart(extraPoints: 3, includeImage: false);

        // 1. TextWriter: emits XML declaration
        string textWriterXml;
        using (StringWriter sw = new())
        {
            source.Serializer.Save(sw);
            textWriterXml = sw.ToString();
        }

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-16\"?>", textWriterXml, StringComparison.Ordinal);

        // 2. Stream: UTF-8 without BOM, no XML declaration, Position reset to 0
        byte[] streamBytes;
        using (MemoryStream ms = new())
        {
            source.Serializer.Save(ms);
            Assert.Equal(0, ms.Position);
            Assert.True(ms.Length > 0);
            streamBytes = ms.ToArray();
        }

        Assert.Equal((byte)'<', streamBytes[0]);
        Assert.StartsWith("<Chart", Encoding.UTF8.GetString(streamBytes), StringComparison.Ordinal);

        // 3. File: UTF-8 without BOM, no XML declaration, identical to Stream output
        string tempFile = Path.Combine(Path.GetTempPath(), $"chart_ser_test_{Guid.NewGuid():N}.xml");
        try
        {
            source.Serializer.Save(tempFile);
            byte[] fileBytes = File.ReadAllBytes(tempFile);
            Assert.Equal(streamBytes, fileBytes);

            using Chart fromFile = new();
            fromFile.Serializer.Load(tempFile);
            AssertRichChartMatches(fromFile, expectedSeries1Points: 6, isBinary: false, expectImage: false);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }

        // 4. XmlWriter (from Start state): emits XML declaration and matches TextWriter output
        StringBuilder xwSb = new();
        XmlWriterSettings xwSettings = new() { Indent = true, IndentChars = "  ", OmitXmlDeclaration = false };
        using (XmlWriter xw = XmlWriter.Create(xwSb, xwSettings))
        {
            source.Serializer.Save(xw);
        }

        Assert.Equal(textWriterXml, xwSb.ToString());

        // 5. XmlWriter (nested inside an already open element): does not throw or emit declaration
        StringBuilder nestedSb = new();
        using (XmlWriter nestedWriter = XmlWriter.Create(nestedSb, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            nestedWriter.WriteStartElement("Wrapper");
            source.Serializer.Save(nestedWriter);
            nestedWriter.WriteEndElement();
        }

        XmlDocument nestedDoc = new();
        nestedDoc.LoadXml(nestedSb.ToString());
        Assert.Equal("Wrapper", nestedDoc.DocumentElement!.Name);
        Assert.NotNull(nestedDoc.SelectSingleNode("/Wrapper/Chart"));

        using Chart fromStream = new();
        using (MemoryStream loadMs = new(streamBytes))
        {
            fromStream.Serializer.Load(loadMs);
        }

        AssertRichChartMatches(fromStream, expectedSeries1Points: 6, isBinary: false, expectImage: false);
    }

    [Fact]
    public void Xml_EmptyChart_WritesRootOnly_WithoutEmptyChildren()
    {
        using Chart empty = new();
        string xml = SaveToXmlString(empty);

        XmlDocument doc = new();
        doc.LoadXml(xml);
        Assert.Equal("Chart", doc.DocumentElement!.Name);
        Assert.Empty(doc.DocumentElement.Attributes);
        Assert.False(doc.DocumentElement.HasChildNodes);
    }

    [Fact]
    public void Xml_LazyPendingStack_HandlesDeepNestedEmptySiblingsBeforeNonEmptyDescendant()
    {
        using Chart chart = new();
        // Exclude ChartArea.Name so ChartAreas -> ChartArea -> AxisY2 all stay pending (savedPendingCount > 0)
        // until AxisY2.MajorGrid flushes the pending stack.
        chart.Serializer.NonSerializableContent = "ChartArea.Name";

        ChartArea area = new();
        area.AxisY2.MajorGrid.Interval = 50d;
        chart.ChartAreas.Add(area);
        // Add an entirely empty second ChartArea (must be omitted)
        chart.ChartAreas.Add(new ChartArea());
        // Add a third non-empty ChartArea after the deep pending branch so any missing WriteEndElement misnests it inside AxisY2/ChartArea
        chart.ChartAreas.Add(new ChartArea { BackColor = Color.Ivory });
        chart.Titles.Add(new Title());
        chart.Legends.Add(new Legend("L1") { Docking = Docking.Bottom });

        string xml = SaveToXmlString(chart);
        XmlDocument doc = new();
        doc.LoadXml(xml);

        // Deep descendant must flush ChartAreas -> ChartArea -> AxisY2 -> MajorGrid properly
        XmlNode? majorGrid = doc.SelectSingleNode("/Chart/ChartAreas/ChartArea/AxisY2/MajorGrid");
        Assert.NotNull(majorGrid);
        Assert.Equal("50", majorGrid!.Attributes?["Interval"]?.Value);

        // Both non-empty ChartAreas must be direct siblings under /Chart/ChartAreas (middle empty one omitted)
        XmlNodeList? areas = doc.SelectNodes("/Chart/ChartAreas/ChartArea");
        Assert.NotNull(areas);
        Assert.Equal(2, areas!.Count);
        Assert.Equal("Ivory", areas[1]!.Attributes?["BackColor"]?.Value);

        // Following sibling collection must be a direct child of /Chart (proves AxisY2/ChartArea/ChartAreas were closed)
        XmlNode? legend = doc.SelectSingleNode("/Chart/Legends/Legend[@Name='L1']");
        Assert.NotNull(legend);
        Assert.Equal("Bottom", legend!.Attributes?["Docking"]?.Value);

        // Empty sibling axes and empty child collections must not be emitted
        Assert.Null(doc.SelectSingleNode("/Chart/ChartAreas/ChartArea/AxisX"));
        Assert.Null(doc.SelectSingleNode("/Chart/ChartAreas/ChartArea/AxisY"));
        Assert.Null(doc.SelectSingleNode("/Chart/ChartAreas/ChartArea/Position"));

        // Verify valid XML round-trip
        using Chart loaded = new();
        LoadFromXmlString(loaded, xml);
        Assert.Equal(50d, loaded.ChartAreas[0].AxisY2.MajorGrid.Interval);
        Assert.Equal(Docking.Bottom, loaded.Legends["L1"].Docking);
    }

    [Fact]
    public void Xml_And_Binary_FilteredDataPoints_OmitEmptyPointsAndCollection()
    {
        using Chart chart = new();
        Series series = new("S1");
        series.Points.Add(new DataPoint(1d, 10d) { Label = "A", Color = Color.Red });
        series.Points.Add(new DataPoint(2d, 20d) { IsEmpty = true });
        chart.Series.Add(series);

        chart.Serializer.NonSerializableContent = "DataPoint.*";

        string xml = SaveToXmlString(chart);
        XmlDocument doc = new();
        doc.LoadXml(xml);
        Assert.Null(doc.SelectSingleNode("//DataPoint"));
        Assert.Null(doc.SelectSingleNode("//Points"));

        using Chart loadedXml = new();
        LoadFromXmlString(loadedXml, xml);
        Assert.Single(loadedXml.Series);
        Assert.Empty(loadedXml.Series[0].Points);

        byte[] binary = SaveToBinaryBytes(chart);
        using Chart loadedBin = new();
        LoadFromBinaryBytes(loadedBin, binary);
        Assert.Single(loadedBin.Series);
        Assert.Empty(loadedBin.Series[0].Points);
    }

    [Fact]
    public void Xml_TemplateMode_OmitsDefaultCollectionItem_AndPreservesNonDefaultIndex()
    {
        using Chart source = new();
        // Item 0 has only Name (skipped in template mode) -> must be omitted completely
        source.Series.Add(new Series("DefaultOnly"));
        // Item 1 has non-default Color -> must be serialized with _Template_="1"
        source.Series.Add(new Series("Styled") { Color = Color.ForestGreen });
        source.Serializer.IsTemplateMode = true;

        string xml = SaveToXmlString(source);
        XmlDocument doc = new();
        doc.LoadXml(xml);

        XmlNodeList? seriesNodes = doc.SelectNodes("/Chart/Series/Series");
        Assert.NotNull(seriesNodes);
        Assert.Single(seriesNodes!);
        Assert.Equal("1", seriesNodes![0]!.Attributes?["_Template_"]?.Value);
        Assert.Equal("ForestGreen", seriesNodes[0]!.Attributes?["Color"]?.Value);
        Assert.Null(seriesNodes[0]!.Attributes?["Name"]);
    }

    [Fact]
    public void Xml_And_Binary_LongYValuesArray_AndSpecialDoubles_RoundTrip()
    {
        double[] longValues = new double[32];
        for (int i = 0; i < longValues.Length; i++)
        {
            longValues[i] = (i + 1) * 123456789.123456d;
        }

        double[] specialValues = [1e-10, 1e20, double.NaN, double.PositiveInfinity, double.NegativeInfinity];

        using Chart source = new();
        Series s = new("LongY") { YValuesPerPoint = 32 };
        s.Points.Add(new DataPoint(1.5d, longValues));
        s.Points.Add(new DataPoint(2.5d, specialValues));
        source.Series.Add(s);

        // XML round-trip (exercises FormatBuffer flush in WriteDoubleArrayAttribute and Span parsing in DoubleArrayConverter)
        string xml = SaveToXmlString(source);
        XmlDocument doc = new();
        doc.LoadXml(xml);
        XmlNodeList? points = doc.SelectNodes("//DataPoint");
        Assert.NotNull(points);
        Assert.Equal(2, points!.Count);
        Assert.True(points[0]!.Attributes!["YValues"]!.Value.Length > 256);

        using Chart loadedXml = new();
        LoadFromXmlString(loadedXml, xml);
        Assert.Equal(longValues, loadedXml.Series["LongY"].Points[0].YValues);
        double[] xmlSpecial = loadedXml.Series["LongY"].Points[1].YValues;
        Assert.Equal(1e-10, xmlSpecial[0]);
        Assert.Equal(1e20, xmlSpecial[1]);
        Assert.True(double.IsNaN(xmlSpecial[2]));
        Assert.True(double.IsPositiveInfinity(xmlSpecial[3]));
        Assert.True(double.IsNegativeInfinity(xmlSpecial[4]));

        // Binary round-trip
        byte[] binary = SaveToBinaryBytes(source);
        using Chart loadedBin = new();
        LoadFromBinaryBytes(loadedBin, binary);
        Assert.Equal(longValues, loadedBin.Series["LongY"].Points[0].YValues);
        double[] binSpecial = loadedBin.Series["LongY"].Points[1].YValues;
        Assert.Equal(1e-10, binSpecial[0]);
        Assert.Equal(1e20, binSpecial[1]);
        Assert.True(double.IsNaN(binSpecial[2]));
        Assert.True(double.IsPositiveInfinity(binSpecial[3]));
        Assert.True(double.IsNegativeInfinity(binSpecial[4]));
    }

    [Fact]
    public void Xml_And_Binary_AllColorKinds_AndColorArrayConverter_RoundTrip()
    {
        Color named = Color.Crimson;
        Color opaqueRgb = Color.FromArgb(10, 20, 30);
        Color translucentArgb = Color.FromArgb(128, 40, 50, 60);

        // Direct ColorArrayConverter checks including Color.Empty at middle and end
        Color[] mixed = [named, Color.Empty, opaqueRgb, translucentArgb];
        string encoded = ColorArrayConverter.ColorArrayToString(mixed);
        Assert.Equal("Crimson; ; 10, 20, 30; 128, 40, 50, 60", encoded);

        Color[] decoded = ColorArrayConverter.StringToColorArray(encoded);
        Assert.Equal(4, decoded.Length);
        Assert.Equal(named, decoded[0]);
        Assert.True(decoded[1].IsEmpty);
        Assert.Equal(opaqueRgb.ToArgb(), decoded[2].ToArgb());
        Assert.Equal(translucentArgb.ToArgb(), decoded[3].ToArgb());
        Assert.Empty(ColorArrayConverter.StringToColorArray(string.Empty));
        Assert.Equal(string.Empty, ColorArrayConverter.ColorArrayToString([]));

        // Full Chart XML + Binary round-trip with named, RGB and ARGB colors on Chart and DataPoint
        using Chart source = new()
        {
            BackColor = opaqueRgb,
            BorderlineColor = translucentArgb,
            Palette = ChartColorPalette.None,
            PaletteCustomColors = [named, opaqueRgb, translucentArgb]
        };
        Series s = new("Colors");
        s.Points.Add(new DataPoint(1d, 5d) { Color = opaqueRgb, MarkerColor = translucentArgb });
        s.Points.Add(new DataPoint(2d, 6d) { Color = named });
        source.Series.Add(s);

        string xml = SaveToXmlString(source);
        XmlDocument doc = new();
        doc.LoadXml(xml);
        Assert.Equal("10, 20, 30", doc.DocumentElement!.Attributes["BackColor"]?.Value);
        Assert.Equal("128, 40, 50, 60", doc.DocumentElement.Attributes["BorderlineColor"]?.Value);
        Assert.Equal("Crimson; 10, 20, 30; 128, 40, 50, 60", doc.DocumentElement.Attributes["PaletteCustomColors"]?.Value);

        using Chart loadedXml = new();
        LoadFromXmlString(loadedXml, xml);
        Assert.Equal(opaqueRgb.ToArgb(), loadedXml.BackColor.ToArgb());
        Assert.Equal(translucentArgb.ToArgb(), loadedXml.BorderlineColor.ToArgb());
        Assert.Equal(3, loadedXml.PaletteCustomColors.Length);
        Assert.Equal(opaqueRgb.ToArgb(), loadedXml.Series["Colors"].Points[0].Color.ToArgb());
        Assert.Equal(translucentArgb.ToArgb(), loadedXml.Series["Colors"].Points[0].MarkerColor.ToArgb());
        Assert.Equal(named, loadedXml.Series["Colors"].Points[1].Color);

        byte[] binary = SaveToBinaryBytes(source);
        using Chart loadedBin = new();
        LoadFromBinaryBytes(loadedBin, binary);
        Assert.Equal(opaqueRgb.ToArgb(), loadedBin.BackColor.ToArgb());
        Assert.Equal(translucentArgb.ToArgb(), loadedBin.BorderlineColor.ToArgb());
        Assert.Equal(opaqueRgb.ToArgb(), loadedBin.Series["Colors"].Points[0].Color.ToArgb());
        Assert.Equal(translucentArgb.ToArgb(), loadedBin.Series["Colors"].Points[0].MarkerColor.ToArgb());
    }

    [Fact]
    public void DoubleArrayConverter_ConvertToAndFrom_HandlesEmptySingleMultipleAndOverflowArrays()
    {
        DoubleArrayConverter converter = new();

        Assert.Equal(string.Empty, converter.ConvertTo(null, CultureInfo.InvariantCulture, Array.Empty<double>(), typeof(string)));
        Assert.Equal("42.5", converter.ConvertTo(null, CultureInfo.InvariantCulture, new[] { 42.5d }, typeof(string)));
        Assert.Equal("1.5,2.25,-3.75", converter.ConvertTo(null, CultureInfo.InvariantCulture, new[] { 1.5d, 2.25d, -3.75d }, typeof(string)));

        double[] longArr = new double[50];
        for (int i = 0; i < longArr.Length; i++)
        {
            longArr[i] = i * 98765.4321d;
        }

        string? serialized = Assert.IsType<string>(converter.ConvertTo(null, CultureInfo.InvariantCulture, longArr, typeof(string)));
        Assert.True(serialized.Length > 256);

        double[]? deserialized = Assert.IsType<double[]>(converter.ConvertFrom(null, CultureInfo.InvariantCulture, serialized));
        Assert.Equal(longArr, deserialized);
    }

    [Fact]
    public void Xml_And_Binary_DerivedDataPoint_SerializesProperties()
    {
        using Chart source = new();
        Series s = new("DerivedPts");
        DerivedDataPoint dp = new()
        {
            XValue = 7.5d,
            YValues = [11.25d],
            Color = Color.FromArgb(10, 20, 30),
            Label = "Derived",
            CustomProperties = "Exploded=True"
        };
        s.Points.Add(dp);
        source.Series.Add(s);

        string xml = SaveToXmlString(source);
        XmlDocument doc = new();
        doc.LoadXml(xml);
        XmlNode? dpNode = doc.SelectSingleNode("//DerivedDataPoint");
        Assert.NotNull(dpNode);
        Assert.Equal("7.5", dpNode!.Attributes?["XValue"]?.Value);
        Assert.Equal("11.25", dpNode.Attributes?["YValues"]?.Value);
        Assert.Equal("10, 20, 30", dpNode.Attributes?["Color"]?.Value);
        Assert.Equal("Derived", dpNode.Attributes?["Label"]?.Value);
        Assert.Equal("Exploded=True", dpNode.Attributes?["CustomProperties"]?.Value);

        byte[] binary = SaveToBinaryBytes(source);
        Assert.NotEmpty(binary);
    }
}
