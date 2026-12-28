using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.DataVisualization.Charting;
using System.Windows.Forms.DataVisualization.Charting.Utilities;

using Xunit;

namespace Tests;

[Collection("ChartTests")]
public class SerializerMetadataCache_Tests
{
    private sealed class SampleParent
    {
        private bool _shouldSerializeFlag = true;

        public string Name { get; set; } = "Initial";

        [DefaultValue(42)]
        public int Count { get; set; } = 42;

        [DefaultValue(null)]
        public string? NullableText { get; set; }

        [SerializationVisibility(SerializationVisibility.Hidden)]
        public string HiddenSecret { get; set; } = "secret";

        [SerializationVisibility(SerializationVisibility.Attribute)]
        public List<int> AttributeList { get; set; } = [1, 2];

        public List<string> ChildList { get; } = [];

        public SampleChild Nested { get; set; } = new();

        public string Tracked { get; set; } = "DefaultTracked";

        public int WeirdShouldSerializeProp { get; set; } = 5;

        public string this[int index]
        {
            get => index.ToString();
            set { }
        }

        public void SetShouldSerializeFlag(bool value) => _shouldSerializeFlag = value;

        private bool ShouldSerializeTracked() => _shouldSerializeFlag;

        private void ResetTracked() => Tracked = "DefaultTracked";

        private object ShouldSerializeWeirdShouldSerializeProp() => _shouldSerializeFlag ? "not-a-bool" : "still-not-a-bool";
    }

    private sealed class SampleChild
    {
        public int Value { get; set; }
    }

    private struct SampleStruct
    {
        public int Number { get; set; }
    }

    private sealed class NoDefaultCtorClass
    {
        public NoDefaultCtorClass(int required)
        {
            Required = required;
        }

        public int Required { get; }
    }

    private sealed class MetadataDerivedChart : Chart
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string CustomTag { get; set; } = "Derived";
    }

    [Fact]
    public void PropertySerializationInfo_CapturesVisibilityDefaultValuesAndCollectionFlags()
    {
        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(typeof(SampleParent));

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.HiddenSecret), out PropertySerializationInfo hiddenProp));
        Assert.Equal(SerializationVisibility.Hidden, hiddenProp.Visibility);
        Assert.True(hiddenProp.IsHidden);
        Assert.False(hiddenProp.SerializeICollAsAttribute);

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.AttributeList), out PropertySerializationInfo attrListProp));
        Assert.Equal(SerializationVisibility.Attribute, attrListProp.Visibility);
        Assert.False(attrListProp.IsHidden);
        Assert.True(attrListProp.IsCollection);
        Assert.True(attrListProp.IsList);
        Assert.True(attrListProp.SerializeICollAsAttribute);
        Assert.True(attrListProp.ShouldSerializeAsAttribute);

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.ChildList), out PropertySerializationInfo childListProp));
        Assert.True(childListProp.IsCollection);
        Assert.True(childListProp.IsList);
        Assert.False(childListProp.SerializeICollAsAttribute);
        Assert.False(childListProp.ShouldSerializeAsAttribute);

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.Nested), out PropertySerializationInfo nestedProp));
        Assert.False(nestedProp.IsCollection);
        Assert.False(nestedProp.ShouldSerializeAsAttribute);

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.Count), out PropertySerializationInfo countProp));
        Assert.True(countProp.HasDefaultValue);
        Assert.Equal(42, countProp.DefaultValue);
        Assert.True(countProp.ShouldSerializeAsAttribute);
        Assert.Equal(SerializerBase.GetStringHashCode(nameof(SampleParent.Count)), countProp.NameHash);

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.NullableText), out PropertySerializationInfo nullableProp));
        Assert.True(nullableProp.HasDefaultValue);
        Assert.Null(nullableProp.DefaultValue);

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.Name), out PropertySerializationInfo nameProp));
        Assert.True(nameProp.IsNameProperty);
        Assert.False(nameProp.HasDefaultValue);
        Assert.Null(nameProp.DefaultValue);
    }

    [Fact]
    public void PropertySerializationInfo_GetValueSetValueShouldSerializeAndReset_WorkCorrectly()
    {
        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(typeof(SampleParent));
        SampleParent instance = new();

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.Count), out PropertySerializationInfo countProp));
        Assert.Equal(42, countProp.GetValue(instance));
        countProp.SetValue(instance, 99);
        Assert.Equal(99, instance.Count);
        Assert.True(countProp.ShouldSerialize(instance));
        Assert.False(countProp.TryInvokeReset(instance));

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.Tracked), out PropertySerializationInfo trackedProp));
        Assert.True(trackedProp.ShouldSerialize(instance));
        instance.SetShouldSerializeFlag(false);
        Assert.False(trackedProp.ShouldSerialize(instance));

        trackedProp.SetValue(instance, "Changed");
        Assert.Equal("Changed", instance.Tracked);
        Assert.True(trackedProp.TryInvokeReset(instance));
        Assert.Equal("DefaultTracked", instance.Tracked);

        Assert.True(typeInfo.TryGetProperty(nameof(SampleParent.WeirdShouldSerializeProp), out PropertySerializationInfo weirdProp));
        Assert.True(weirdProp.ShouldSerialize(instance));
    }

    [Fact]
    public void PropertySerializationInfo_ValueTypeOwner_FallsBackToReflection()
    {
        TypeSerializationInfo structInfo = SerializerMetadataCache.GetTypeInfo(typeof(SampleStruct));
        Assert.True(structInfo.TryGetProperty(nameof(SampleStruct.Number), out PropertySerializationInfo numberProp));

        object boxed = new SampleStruct { Number = 7 };
        Assert.Equal(7, numberProp.GetValue(boxed));
        numberProp.SetValue(boxed, 123);
        Assert.Equal(123, numberProp.GetValue(boxed));
    }

    [Fact]
    public void PropertySerializationInfo_ExcludesIndexersFromNameLookup_AndFlagsIsIndexer()
    {
        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(typeof(SampleParent));
        Assert.False(typeInfo.TryGetProperty("Item", out _));

        PropertySerializationInfo? indexerProp = null;
        foreach (PropertySerializationInfo prop in typeInfo.Properties)
        {
            if (prop.IsIndexer)
            {
                indexerProp = prop;
                break;
            }
        }

        Assert.NotNull(indexerProp);
        Assert.True(indexerProp.IsItemName);
    }

    [Fact]
    public void PropertySerializationInfo_ResolvesConvertersForChartTypes()
    {
        TypeSerializationInfo dpInfo = SerializerMetadataCache.GetTypeInfo(typeof(DataPoint));
        Assert.True(dpInfo.TryGetProperty(nameof(DataPoint.YValues), out PropertySerializationInfo yValuesProp));
        Assert.IsType<DoubleArrayConverter>(yValuesProp.Converter);
        Assert.True(yValuesProp.CanConvertToString);
        Assert.True(yValuesProp.CanConvertFromString);
        Assert.True(yValuesProp.IsCollection);
        Assert.True(yValuesProp.SerializeICollAsAttribute);
        Assert.True(yValuesProp.ShouldSerializeAsAttribute);

        TypeSerializationInfo areaInfo = SerializerMetadataCache.GetTypeInfo(typeof(ChartArea));
        Assert.True(areaInfo.TryGetProperty(nameof(ChartArea.Position), out PropertySerializationInfo positionProp));
        Assert.IsType<ElementPositionConverter>(positionProp.Converter);
        Assert.False(positionProp.ShouldSerializeAsAttribute);

        TypeSerializationInfo seriesInfo = SerializerMetadataCache.GetTypeInfo(typeof(Series));
        Assert.True(seriesInfo.TryGetProperty(nameof(Series.Font), out PropertySerializationInfo fontProp));
        Assert.True(fontProp.ShouldSerializeAsAttribute);
        Assert.True(seriesInfo.TryGetProperty(nameof(Series.Color), out PropertySerializationInfo colorProp));
        Assert.True(colorProp.ShouldSerializeAsAttribute);
    }

    [Fact]
    public void TypeSerializationInfo_PrefersMostDerivedShadowedProperties_AndFlagsChartBaseProperties()
    {
        TypeSerializationInfo chartInfo = SerializerMetadataCache.GetTypeInfo(typeof(Chart));

        Assert.True(chartInfo.TryGetProperty(nameof(Chart.Size), out PropertySerializationInfo sizeProp));
        Assert.Equal(typeof(Chart), sizeProp.PropertyInfo.DeclaringType);
        Assert.False(sizeProp.IsChartBasePropertyForRoot);

        Assert.True(chartInfo.TryGetProperty(nameof(Chart.Font), out PropertySerializationInfo fontProp));
        Assert.Equal(typeof(Chart), fontProp.PropertyInfo.DeclaringType);
        Assert.False(fontProp.IsChartBasePropertyForRoot);

        Assert.True(chartInfo.TryGetProperty(nameof(Chart.AllowDrop), out PropertySerializationInfo allowDropProp));
        Assert.True(allowDropProp.IsChartBasePropertyForRoot);

        Assert.False(chartInfo.TryGetPropertyByHash(allowDropProp.NameHash, isRoot: true, out _));
        Assert.True(chartInfo.TryGetPropertyByHash(allowDropProp.NameHash, isRoot: false, out PropertySerializationInfo allowDropAsChild));
        Assert.Equal(nameof(Chart.AllowDrop), allowDropAsChild.Name);

        Assert.True(chartInfo.TryGetProperty(nameof(Chart.Series), out PropertySerializationInfo seriesProp));
        Assert.True(chartInfo.TryGetPropertyByHash(seriesProp.NameHash, isRoot: true, out PropertySerializationInfo seriesByHash));
        Assert.Equal(nameof(Chart.Series), seriesByHash.Name);

        TypeSerializationInfo derivedInfo = SerializerMetadataCache.GetTypeInfo(typeof(MetadataDerivedChart));
        Assert.True(derivedInfo.TryGetProperty(nameof(MetadataDerivedChart.CustomTag), out PropertySerializationInfo customTagProp));
        Assert.False(customTagProp.IsChartBasePropertyForRoot);
        Assert.True(derivedInfo.TryGetProperty(nameof(Chart.AllowDrop), out PropertySerializationInfo derivedAllowDropProp));
        Assert.True(derivedAllowDropProp.IsChartBasePropertyForRoot);

        Assert.False(chartInfo.TryGetProperty(null, out _));
        Assert.False(chartInfo.TryGetProperty("DefinitelyNonExistentProperty", out _));
    }

    [Fact]
    public void TypeSerializationInfo_ResolvesListItemTypeNamesByHash_IncludingDerivedAnnotations()
    {
        TypeSerializationInfo seriesCollInfo = SerializerMetadataCache.GetTypeInfo(typeof(SeriesCollection));
        short seriesHash = SerializerBase.GetStringHashCode(nameof(Series));
        Assert.Equal(nameof(Series), seriesCollInfo.ResolveListItemTypeNameByHash(seriesHash));
        Assert.Equal(string.Empty, seriesCollInfo.ResolveListItemTypeNameByHash(0));

        TypeSerializationInfo annotationCollInfo = SerializerMetadataCache.GetTypeInfo(typeof(AnnotationCollection));
        Assert.Equal(nameof(Annotation), annotationCollInfo.ResolveListItemTypeNameByHash(SerializerBase.GetStringHashCode(nameof(Annotation))));
        Assert.Equal(nameof(TextAnnotation), annotationCollInfo.ResolveListItemTypeNameByHash(SerializerBase.GetStringHashCode(nameof(TextAnnotation))));
        Assert.Equal(nameof(RectangleAnnotation), annotationCollInfo.ResolveListItemTypeNameByHash(SerializerBase.GetStringHashCode(nameof(RectangleAnnotation))));

        TypeSerializationInfo nonListInfo = SerializerMetadataCache.GetTypeInfo(typeof(SampleChild));
        Assert.Equal(string.Empty, nonListInfo.ResolveListItemTypeNameByHash(seriesHash));
    }

    [Fact]
    public void TypeSerializationInfo_CreateInstance_HandlesClassStructAbstractAndNoDefaultCtor()
    {
        TypeSerializationInfo seriesInfo = SerializerMetadataCache.GetTypeInfo(typeof(Series));
        Assert.NotNull(seriesInfo.CreateInstance);
        Assert.IsType<Series>(seriesInfo.CreateInstance());

        TypeSerializationInfo structInfo = SerializerMetadataCache.GetTypeInfo(typeof(SampleStruct));
        Assert.NotNull(structInfo.CreateInstance);
        Assert.IsType<SampleStruct>(structInfo.CreateInstance());

        TypeSerializationInfo abstractInfo = SerializerMetadataCache.GetTypeInfo(typeof(Annotation));
        Assert.Null(abstractInfo.CreateInstance);

        TypeSerializationInfo noCtorInfo = SerializerMetadataCache.GetTypeInfo(typeof(NoDefaultCtorClass));
        Assert.Null(noCtorInfo.CreateInstance);
    }

    [Fact]
    public void ListItemAccessor_And_SerializerMetadataCache_ResolveAndCacheMetadata()
    {
        TypeSerializationInfo first = SerializerMetadataCache.GetTypeInfo(typeof(Series));
        TypeSerializationInfo second = SerializerMetadataCache.GetTypeInfo(typeof(Series));
        Assert.Same(first, second);

        using Chart chart = new();
        chart.Series.Add("Alpha");
        chart.Series.Add("Beta");

        ListItemAccessor seriesAccessor = SerializerMetadataCache.GetListItemAccessor(typeof(SeriesCollection), null);
        Assert.NotNull(seriesAccessor.StringIndexer);
        Assert.NotNull(seriesAccessor.StringIndexOf);
        Assert.Equal(typeof(Series), seriesAccessor.TargetItemType);
        Assert.NotNull(seriesAccessor.Factory);
        Assert.IsType<Series>(seriesAccessor.Factory());
        Assert.Equal(0, seriesAccessor.StringIndexOf(chart.Series, "Alpha"));
        Assert.Equal(1, seriesAccessor.StringIndexOf(chart.Series, "Beta"));
        Assert.Equal(-1, seriesAccessor.StringIndexOf(chart.Series, "Missing"));

        ListItemAccessor annotationAccessor = SerializerMetadataCache.GetListItemAccessor(typeof(AnnotationCollection), typeof(TextAnnotation));
        Assert.Equal(typeof(TextAnnotation), annotationAccessor.TargetItemType);
        Assert.NotNull(annotationAccessor.Factory);
        Assert.IsType<TextAnnotation>(annotationAccessor.Factory());

        Assert.Equal(typeof(Series), SerializerMetadataCache.ResolveChartTypeByName("Series"));
        Assert.Equal(typeof(TextAnnotation), SerializerMetadataCache.ResolveChartTypeByName("textannotation"));
        Assert.Null(SerializerMetadataCache.ResolveChartTypeByName(null));
        Assert.Null(SerializerMetadataCache.ResolveChartTypeByName(string.Empty));
        Assert.Null(SerializerMetadataCache.ResolveChartTypeByName("NonExistentChartType"));

        string? qualifiedName = typeof(DoubleArrayConverter).AssemblyQualifiedName;
        Assert.NotNull(qualifiedName);
        TypeConverter c1 = SerializerMetadataCache.FindConverterByTypeName(qualifiedName);
        TypeConverter c2 = SerializerMetadataCache.FindConverterByTypeName(qualifiedName);
        Assert.IsType<DoubleArrayConverter>(c1);
        Assert.Same(c1, c2);
        Assert.Null(SerializerMetadataCache.FindConverterByTypeName("System.Unknown.NonExistentConverter"));
    }

    [Fact]
    public void PropertySerializationInfo_ComputesFastValueKind_AndFallsBackForCustomConverters()
    {
        TypeSerializationInfo dpInfo = SerializerMetadataCache.GetTypeInfo(typeof(DataPoint));
        Assert.True(dpInfo.TryGetProperty(nameof(DataPoint.XValue), out PropertySerializationInfo xProp));
        Assert.Equal(FastXmlValueKind.Double, xProp.FastValueKind);

        Assert.True(dpInfo.TryGetProperty(nameof(DataPoint.YValues), out PropertySerializationInfo yProp));
        Assert.Equal(FastXmlValueKind.DoubleArray, yProp.FastValueKind);

        Assert.True(dpInfo.TryGetProperty(nameof(DataPoint.IsEmpty), out PropertySerializationInfo emptyProp));
        Assert.Equal(FastXmlValueKind.Boolean, emptyProp.FastValueKind);

        Assert.True(dpInfo.TryGetProperty(nameof(DataPoint.Label), out PropertySerializationInfo labelProp));
        Assert.Equal(FastXmlValueKind.String, labelProp.FastValueKind);

        Assert.True(dpInfo.TryGetProperty(nameof(DataPoint.Color), out PropertySerializationInfo colorProp));
        Assert.Equal(FastXmlValueKind.Color, colorProp.FastValueKind);

        Assert.True(dpInfo.TryGetProperty(nameof(DataPoint.BorderWidth), out PropertySerializationInfo bwProp));
        Assert.Equal(FastXmlValueKind.Int32, bwProp.FastValueKind);

        Assert.True(dpInfo.TryGetProperty(nameof(DataPoint.Font), out PropertySerializationInfo fontProp));
        Assert.Equal(FastXmlValueKind.Font, fontProp.FastValueKind);

        TypeSerializationInfo chartInfo = SerializerMetadataCache.GetTypeInfo(typeof(Chart));
        Assert.True(chartInfo.TryGetProperty(nameof(Chart.PaletteCustomColors), out PropertySerializationInfo paletteColorsProp));
        Assert.Equal(FastXmlValueKind.ColorArray, paletteColorsProp.FastValueKind);

        TypeSerializationInfo namedImageInfo = SerializerMetadataCache.GetTypeInfo(typeof(NamedImage));
        Assert.True(namedImageInfo.TryGetProperty(nameof(NamedImage.Image), out PropertySerializationInfo imgProp));
        Assert.Equal(FastXmlValueKind.Image, imgProp.FastValueKind);

        TypeSerializationInfo posInfo = SerializerMetadataCache.GetTypeInfo(typeof(ElementPosition));
        Assert.True(posInfo.TryGetProperty(nameof(ElementPosition.X), out PropertySerializationInfo posXProp));
        Assert.Equal(FastXmlValueKind.Single, posXProp.FastValueKind);

        // Properties with specialized converters must not use FastXmlValueKind primitives
        TypeSerializationInfo axisInfo = SerializerMetadataCache.GetTypeInfo(typeof(Axis));
        Assert.True(axisInfo.TryGetProperty(nameof(Axis.Minimum), out PropertySerializationInfo minProp));
        Assert.Equal(FastXmlValueKind.None, minProp.FastValueKind);
        Assert.True(axisInfo.TryGetProperty(nameof(Axis.Interval), out PropertySerializationInfo intervalProp));
        Assert.Equal(FastXmlValueKind.None, intervalProp.FastValueKind);
    }

    [Fact]
    public void TypeSerializationInfo_SplitsXmlAttributeAndChildProperties_ExcludingHiddenAndIndexers()
    {
        TypeSerializationInfo parentInfo = SerializerMetadataCache.GetTypeInfo(typeof(SampleParent));

        Assert.All(parentInfo.XmlAttributeProperties, p =>
        {
            Assert.False(p.IsHidden);
            Assert.True(p.ShouldSerializeAsAttribute);
            Assert.False(p.IsItemName);
        });

        Assert.All(parentInfo.XmlChildProperties, p =>
        {
            Assert.False(p.IsHidden);
            Assert.False(p.IsItemName);
            Assert.True((p.IsCollection && !p.SerializeICollAsAttribute) || !p.ShouldSerializeAsAttribute);
        });

        Assert.Contains(parentInfo.XmlAttributeProperties, p => p.Name == nameof(SampleParent.Name));
        Assert.Contains(parentInfo.XmlAttributeProperties, p => p.Name == nameof(SampleParent.AttributeList));
        Assert.DoesNotContain(parentInfo.XmlAttributeProperties, p => p.Name == nameof(SampleParent.HiddenSecret));
        Assert.DoesNotContain(parentInfo.XmlChildProperties, p => p.Name == nameof(SampleParent.HiddenSecret));
        Assert.Contains(parentInfo.XmlChildProperties, p => p.Name == nameof(SampleParent.Nested));
        Assert.Contains(parentInfo.XmlChildProperties, p => p.Name == nameof(SampleParent.ChildList));
    }

    [Fact]
    public void SerializerMetadataCache_CachesCommonCustomProperties_NamesAndDataPointMetadata()
    {
        string[] names = SerializerMetadataCache.CommonCustomPropertyNames;
        PropertySerializationInfo[] props = SerializerMetadataCache.DataPointCommonCustomProperties;
        Assert.Equal(names.Length, props.Length);

        foreach (CommonCustomProperties value in Enum.GetValues<CommonCustomProperties>())
        {
            int idx = (int)value;
            Assert.Equal(value.ToString(), names[idx]);
        }

        PropertySerializationInfo colorProp = props[(int)CommonCustomProperties.Color];
        Assert.NotNull(colorProp);
        Assert.Equal(nameof(DataPoint.Color), colorProp.Name);
        Assert.Equal(FastXmlValueKind.Color, colorProp.FastValueKind);

        PropertySerializationInfo labelProp = props[(int)CommonCustomProperties.Label];
        Assert.NotNull(labelProp);
        Assert.Equal(nameof(DataPoint.Label), labelProp.Name);
        Assert.Equal(FastXmlValueKind.String, labelProp.FastValueKind);
    }
}
