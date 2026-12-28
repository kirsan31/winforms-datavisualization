// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

//
//  Purpose:
//  :
//  Chart serializer allows persisting of all chart data and
//  settings into the stream or file using XML or binary format.
//  This data can be later loaded back into the chart completely
//  restoring its state. Serialize can also be used to reset chart
//  control state to its default values.
//  Both XML and Binary serialization methods use reflection to
//  discover class properties which need to be serialized. Only
//  properties with non-default values are persisted. Full Trust
//  is required to use chartserialization.
//  SerializeBase class implements all the chart serializer
//  properties and methods to reset chart content. XmlFormatSerializer
//  and BinaryFormatSerializer classes derive from the SerializeBase
//  class and provide saving and loading functionality for XML and
//  binary format.
//  By default, all chart content is Saved, Loaded or Reset, but
//  this can be changed using serializer Content, SerializableContent
//  and NonSerializableContent properties. Content property allows a
//  simple way to serialize everything, appearance or just chart data.
//  SerializableContent and NonSerializableContent properties provide
//  more control over what is being persisted and they override the
//  Content property settings. Each of the properties is a string
//  which is a comma-separated listing of all chart properties to be
//  serialized. The syntax of this property is "Class.Property[,Class.Property]",
//  and wildcards may be used (represented by an asterisk). For example,
//  to serialize all chart BackColor properties set this property to
//  "*.BackColor".
//

using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;

using Size = System.Drawing.Size;

namespace System.Windows.Forms.DataVisualization.Charting.Utilities;

#region Serialization enumerations

/// <summary>
/// Enumeration which describes how to persist property during the serialization
/// </summary>
internal enum SerializationVisibility
{
    /// <summary>
    /// Do not serialize
    /// </summary>
    Hidden,

    /// <summary>
    /// Serialize as XML attribute
    /// </summary>
    Attribute,

    /// <summary>
    /// Serialize as XML element
    /// </summary>
    Element
}

/// <summary>
/// Determines chart current serialization status.
/// </summary>
internal enum SerializationStatus
{
    /// <summary>
    /// Chart is not serializing
    /// </summary>
    None,

    /// <summary>
    /// Chart is loading
    /// </summary>
    Loading,

    /// <summary>
    /// Chart is saving
    /// </summary>
    Saving,

    /// <summary>
    /// Chart is resetting
    /// </summary>
    Resetting
}

#endregion Serialization enumerations

/// <summary>
/// Attribute which describes how to persist property during the serialization.
/// </summary>
[AttributeUsage(AttributeTargets.All)]
internal sealed class SerializationVisibilityAttribute : Attribute
{
    #region Constructor

    /// <summary>
    /// Public constructor
    /// </summary>
    /// <param name="visibility">Serialization visibility.</param>
    internal SerializationVisibilityAttribute(SerializationVisibility visibility)
    {
        this.Visibility = visibility;
    }

    #endregion Constructor

    #region Properties

    /// <summary>
    /// Serialization visibility property
    /// </summary>
    public SerializationVisibility Visibility { get; } = SerializationVisibility.Attribute;

    #endregion Properties
}

/// <summary>
/// Base class of the serializers. Common properties and methods for all serializers.
/// </summary>
internal abstract class SerializerBase
{
    #region Fields


    /// <summary>
    /// Indicates that object properties are reset before loading
    /// </summary>

    /// <summary>
    /// Comma separated list of serializable (Save/Load/Reset) properties. "ClassName.PropertyName"
    /// </summary>
    private string _serializableContent = string.Empty;

    /// <summary>
    /// Comma separated list of NON serializable (Save/Load/Reset) properties. "ClassName.PropertyName"
    /// </summary>
    private string _nonSerializableContent = string.Empty;

    /// <summary>
    /// Font converters used while serializing/deserializing
    /// </summary>
    internal static FontConverter fontConverter = new FontConverter();

    /// <summary>
    /// Color converters used while serializing/deserializing
    /// </summary>
    internal static ColorConverter colorConverter = new ColorConverter();

    /// <summary>
    /// Hash code provider.
    /// </summary>
    protected static StringComparer hashCodeProvider = StringComparer.OrdinalIgnoreCase;

    #endregion Fields

    #region Public properties

    /// <summary>
    /// Indicates that unknown properties and elements will be
    /// ignored without throwing an exception.
    /// </summary>
    internal bool IsUnknownAttributeIgnored { get; set; }

    /// <summary>
    /// Indicates that serializer works in template creation mode
    /// </summary>
    internal bool IsTemplateMode { get; set; }

    /// <summary>
    /// Indicates that object properties are reset to default
    /// values before loading.
    /// </summary>
    internal bool IsResetWhenLoading { get; set; } = true;

    /// <summary>
    /// Comma separated list of serializable (Save/Load/Reset) properties.
    /// "ClassName.PropertyName,[ClassName.PropertyName]".
    /// </summary>
    internal string SerializableContent
    {
        get => _serializableContent;
        set
        {
            _serializableContent = value;

            // Reset list
            serializableContentList = null;
        }
    }

    /// <summary>
    /// Comma separated list of serializable (Save/Load/Reset) properties.
    /// "ClassName.PropertyName,[ClassName.PropertyName]".
    /// </summary>
    internal string NonSerializableContent
    {
        get => _nonSerializableContent;
        set
        {
            _nonSerializableContent = value;

            // Reset list
            nonSerializableContentList = null;
        }
    }

    #endregion Public properties

    #region Resetting methods

    /// <summary>
    /// Reset properties of the object to default values.
    /// </summary>
    /// <param name="objectToReset">Object to be reset.</param>
    internal virtual void ResetObjectProperties(object objectToReset)
    {
        // Reset object properties
        ResetObjectProperties(objectToReset, null, GetObjectName(objectToReset));
    }

    /// <summary>
    /// Reset properties of the object to default values.
    /// Method is called recursively to reset child objects properties.
    /// </summary>
    /// <param name="objectToReset">Object to be reset.</param>
    /// <param name="parent">Parent of the reset object.</param>
    /// <param name="elementName">Object element name.</param>
    internal virtual void ResetObjectProperties(object objectToReset, object parent, string elementName)
    {
        // Check input parameters
        if (objectToReset == null)
        {
            return;
        }


        // Check if object is a list
        if (objectToReset is IList list && IsSerializableContent(elementName, parent))
        {
            // Reset list by clearing all the items
            list.Clear();
            return;
        }

        // Retrieve cached properties metadata of the object
        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(objectToReset.GetType());
        bool isRoot = parent is null;
        foreach (PropertySerializationInfo prop in typeInfo.Properties)
        {
            // Hidden property
            if (prop.IsHidden)
            {
                continue;
            }

            // Check if this property should be reset
            bool resetProperty = IsSerializableContent(prop.Name, typeInfo.TypeName);

            // Skip inherited properties from the root object
            if (isRoot && prop.IsChartBasePropertyForRoot)
            {
                continue;
            }

            // Reset list
            if (prop.IsList)
            {
                if (resetProperty)
                {
                    // Check if collection has "Reset" method
                    if (!prop.TryInvokeReset(objectToReset))
                    {
                        // Reset list by clearing all the items
                        ((IList)prop.GetValue(objectToReset)).Clear();
                    }
                }
                else
                {
                    // Reset objects of the list
                    foreach (object listObject in (IList)prop.GetValue(objectToReset))
                    {
                        ResetObjectProperties(listObject, objectToReset, GetObjectName(listObject));
                    }
                }
            }

            // Reset public properties with Get and Set methods
            else if (prop.CanRead && prop.CanWrite)
            {
                // Skip indexes
                if (prop.IsItemName)
                {
                    continue;
                }

                // Skip Names
                if (prop.IsNameProperty)
                {
                    continue;
                }

                // Reset inner properties
                if (prop.ShouldSerializeAsAttribute)
                {
                    if (resetProperty && prop.PropertyDescriptor is not null)
                    {
                        if (prop.HasDefaultValue)
                        {
                            // Get property object
                            object objectProperty = prop.GetValue(objectToReset);
                            if (objectProperty is null)
                            {
                                if (prop.DefaultValue is not null)
                                {
                                    prop.PropertyDescriptor.SetValue(objectToReset, prop.DefaultValue);
                                }
                            }
                            else if (!objectProperty.Equals(prop.DefaultValue))
                            {
                                prop.PropertyDescriptor.SetValue(objectToReset, prop.DefaultValue);
                            }
                        }
                        else
                        {
                            // Check if property has "Reset" method
                            prop.TryInvokeReset(objectToReset);
                        }
                    }
                }
                else
                {
                    // Reset inner object
                    ResetObjectProperties(prop.GetValue(objectToReset), objectToReset, prop.Name);
                }
            }
        }

        return;
    }

    #endregion Resetting methods

    #region Abstract Serialization/Deserialization methods

    /// <summary>
    /// Serialize specified object into the destination object.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="destination">Destination of the serialization.</param>
    internal abstract void Serialize(object objectToSerialize, object destination);

    /// <summary>
    /// Deserialize specified object from the source object.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="source">Source of the deserialization.</param>
    internal abstract void Deserialize(object objectToDeserialize, object source);

    #endregion Abstract Serialization/Deserialization methods

    #region Protected helper methods

    /// <summary>
    /// Converts specified font object into a string.
    /// </summary>
    /// <param name="font">Font object to convert.</param>
    /// <returns>String that contains font data.</returns>
    internal static string FontToString(Font font)
    {
        // Save basic properties persisted by font converter
        string fontData = fontConverter.ConvertToInvariantString(font);

        // Persist properties not serialiazed by the converter
        if (font.GdiCharSet != 1)
        {
            fontData += ", GdiCharSet=" + font.GdiCharSet.ToString(CultureInfo.InvariantCulture);
        }

        if (font.GdiVerticalFont)
        {
            fontData += ", GdiVerticalFont";
        }

        return fontData;
    }

    /// <summary>
    /// Converts string data into a font object.
    /// </summary>
    /// <param name="fontString">String with font data.</param>
    /// <returns>Newly created font object.</returns>
    internal static Font FontFromString(string fontString)
    {
        // Check if string contains non-standard values "GdiCharSet" or "GdiVerticalFont"
        string standardData = fontString;
        byte gdiCharSet = 1;
        bool gdiVerticalFont = false;
        int charIndex = fontString.IndexOf(", GdiCharSet=", StringComparison.Ordinal);
        if (charIndex >= 0)
        {
            // Read value
            var val = fontString.AsSpan(charIndex + 13);
            int commaIndex = val.IndexOf(',');
            if (commaIndex >= 0)
                val = val[..commaIndex];

            gdiCharSet = (byte)int.Parse(val, provider: CultureInfo.InvariantCulture);
            // Truncate standard data string
            if (standardData.Length > charIndex)
                standardData = standardData[..charIndex];
        }

        charIndex = fontString.IndexOf(", GdiVerticalFont", StringComparison.Ordinal);
        if (charIndex >= 0)
        {
            gdiVerticalFont = true;
            // Truncate standard data string
            if (standardData.Length > charIndex)
            {
                standardData = standardData[..charIndex];
            }
        }

        // Create Font object from standard parameters
        Font font = (Font)fontConverter.ConvertFromInvariantString(standardData);
        // check if non-standard parameters provided
        if (gdiVerticalFont || gdiCharSet != 1)
        {
            Font newFont = new Font(
                font.Name,
                font.SizeInPoints,
                font.Style,
                GraphicsUnit.Point,
                gdiCharSet,
                gdiVerticalFont);

            font.Dispose();
            return newFont;
        }

        return font;
    }

    /// <summary>
    /// Returns a hash code of a specified string.
    /// </summary>
    /// <param name="str">String to get the hash code for.</param>
    /// <returns>String hash code.</returns>
    internal static short GetStringHashCode(string str)
    {
        return (short)(hashCodeProvider.GetHashCode(str) + str.Length * 2);
    }

    /// <summary>
    /// Reads hash ID from the specified binary reader.
    /// </summary>
    /// <param name="reader">Binary reader to get the data from.</param>
    /// <returns>Property name or collection member type ID.</returns>
    internal static short ReadHashID(BinaryReader reader)
    {
        // For later versions return ID without transformations
        return reader.ReadInt16();
    }

    /// <summary>
    /// Checks if property belongs to the base class of the chart "Control".
    /// </summary>
    /// <param name="objectToSerialize">Serializable object.</param>
    /// <param name="parent">Object parent.</param>
    /// <param name="pi">Serializable property information.</param>
    /// <returns>True if property belongs to the base class.</returns>
    internal static bool IsChartBaseProperty(object objectToSerialize, object parent, PropertyInfo pi)
    {
        bool result = false;

        // Check only for the root object
        if (parent == null)
        {
            Type currentType = objectToSerialize.GetType();
            while (currentType != null)
            {
                if (pi.DeclaringType == currentType)
                {
                    result = false;
                    break;
                }

                // Check if it's a chart class
                if (currentType == typeof(Chart))
                {
                    result = true;
                    break;
                }

                // Get base class type
                currentType = currentType.BaseType;
            }
        }

        return result;
    }

    /// <summary>
    /// Converts Image object into the BASE64 encoded string
    /// </summary>
    /// <param name="image">Image to convert.</param>
    /// <returns>BASE64 encoded image data.</returns>
    internal static string ImageToString(Image image)
    {
        // Save image into the stream using BASE64 encoding
        MemoryStream imageStream = new MemoryStream();
        image.Save(imageStream, ImageFormat.Png);
        imageStream.Seek(0, SeekOrigin.Begin);

        // Create XmlTextWriter and save image in BASE64
        StringBuilder stringBuilder = new StringBuilder();
        XmlTextWriter textWriter = new XmlTextWriter(new StringWriter(stringBuilder, CultureInfo.InvariantCulture));
        byte[] imageByteData = imageStream.ToArray();
        textWriter.WriteBase64(imageByteData, 0, imageByteData.Length);

        // Close image stream
        textWriter.Close();
        imageStream.Close();

        return stringBuilder.ToString();
    }

    /// <summary>
    /// Converts BASE64 encoded string to image.
    /// </summary>
    /// <param name="data">BASE64 encoded data.</param>
    /// <returns>Image.</returns>
    internal static Image ImageFromString(string data)
    {
        // Create XML text reader
        byte[] buffer = new byte[1000];
        MemoryStream imageStream = new MemoryStream();
        XmlTextReader textReader = new XmlTextReader(new StringReader("<base64>" + data + "</base64>"))
        {
            DtdProcessing = DtdProcessing.Ignore
        };

        // Read tags and BASE64 encoded data
        textReader.Read();
        int bytesRead;
        while ((bytesRead = textReader.ReadBase64(buffer, 0, 1000)) > 0)
        {
            imageStream.Write(buffer, 0, bytesRead);
        }

        textReader.Read();

        // Create image from stream
        imageStream.Seek(0, SeekOrigin.Begin);
        using Image tempImage = Image.FromStream(imageStream);
        Bitmap image = new Bitmap(tempImage);	// !!! .Net bug when image source stream is closed - can create brush using the image
        image.SetResolution(tempImage.HorizontalResolution, tempImage.VerticalResolution); //The bitmap created using the constructor does not copy the resolution of the image

        // Close image stream
        textReader.Close();
        imageStream.Close();

        return image;
    }

    /// <summary>
    /// Get the name of the object class
    /// </summary>
    /// <param name="obj">Object to get the name of.</param>
    /// <returns>Name of the object class (without namespace).</returns>
    internal static string GetObjectName(object obj)
    {
        return SerializerMetadataCache.GetTypeInfo(obj.GetType()).TypeName;
    }

    /// <summary>
    /// Create new empty item for the list.
    /// AxisName of the objects is determined by the return type of the indexer.
    /// </summary>
    /// <param name="list">List used to detect type of the item objects.</param>
    /// <param name="itemTypeName">Name of collection type.</param>
    /// <param name="itemName">Optional item name to return.</param>
    /// <param name="reusedObject">Indicates that object with specified name was already in the collection and it being reused.</param>
    /// <returns>New list item object.</returns>
    internal static object GetListNewItem(IList list, string itemTypeName, ref string itemName, ref bool reusedObject)
    {
        // Get type of item in collection
        Type itemType = SerializerMetadataCache.ResolveChartTypeByName(itemTypeName);

        reusedObject = false;
        ListItemAccessor accessor = SerializerMetadataCache.GetListItemAccessor(list.GetType(), itemType);
        PropertyInfo pi = accessor.StringIndexer;
        if (pi is not null)
        {
            // Try to get object by name using the indexer
            if (itemName?.Length > 0)
            {
                bool itemChecked = false;
                if (accessor.StringIndexOf is not null)
                {
                    try
                    {
                        int index = accessor.StringIndexOf(list, itemName);
                        itemChecked = true;

                        if (index != -1)
                        {
                            object objByName = list[index];
                            if (objByName is not null)
                            {
                                // If we are in named list and have existing element with same name - we not need to erase those names on depended elements while removing.
                                INameController chartNC = list as INameController;
                                if (chartNC is not null)
                                    chartNC.IsColectionEditing = true;

                                try
                                {
                                    // Remove found object from the list
                                    list.Remove(objByName);
                                }
                                finally
                                {
                                    if (chartNC is not null)
                                        chartNC.IsColectionEditing = false;
                                }

                                // Return found object
                                reusedObject = true;
                                return objByName;
                            }
                        }
                    }
                    catch (ArgumentException)
                    {
                    }
                    catch (TargetException)
                    {
                    }
                    catch (TargetInvocationException)
                    {
                    }
                }

                if (!itemChecked)
                {
                    object objByName;
                    try
                    {
                        objByName = pi.GetValue(list, [itemName]);
                    }
                    catch (ArgumentException)
                    {
                        objByName = null;
                    }
                    catch (TargetException)
                    {
                        objByName = null;
                    }
                    catch (TargetInvocationException)
                    {
                        objByName = null;
                    }

                    if (objByName is not null)
                    {
                        // If we are in named list and have existing element with same name - we not need to erase those names on depended elements while removing.
                        INameController chartNC = list as INameController;
                        if (chartNC is not null)
                            chartNC.IsColectionEditing = true;

                        try
                        {
                            // Remove found object from the list
                            list.Remove(objByName);
                        }
                        catch (NotSupportedException)
                        {
                        }
                        finally
                        {
                            if (chartNC is not null)
                                chartNC.IsColectionEditing = false;
                        }

                        // Return found object
                        reusedObject = true;
                        return objByName;
                    }
                }

                itemName = null;
            }
        }

        if (accessor.Factory is null)
        {
            Type targetType = accessor.TargetItemType ?? pi?.PropertyType;
            throw new InvalidOperationException(SR.ExceptionChartSerializerDefaultConstructorUndefined(targetType?.ToString() ?? string.Empty));
        }

        return accessor.Factory();
    }

    /// <summary>
    /// Returns <see langword="true" /> if the object property should be serialized as
    /// parent element attribute. Otherwise as a child element.
    /// </summary>
    /// <param name="pi">Property information.</param>
    /// <param name="parent">Object that the property belongs to.</param>
    /// <returns><see langword="true" /> if property should be serialized as attribute.</returns>
    internal static bool ShouldSerializeAsAttribute(PropertyInfo pi, object parent)
    {
        if (parent is not null &&
            SerializerMetadataCache.GetTypeInfo(parent.GetType()).TryGetProperty(pi.Name, out PropertySerializationInfo propInfo))
        {
            return propInfo.ShouldSerializeAsAttribute;
        }

        // If a simple type - serialize as property
        if (!pi.PropertyType.IsClass)
        {
            return true;
        }

        // Some classes are serialized as properties
        if (pi.PropertyType == typeof(string) ||
            pi.PropertyType == typeof(Font) ||
            pi.PropertyType == typeof(Color) ||
            pi.PropertyType == typeof(Image))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Determines if this property should be serialized as attribute.
    /// </summary>
    /// <param name="pi">Property information.</param>
    /// <param name="objectToSerialize">Object that the property belongs to.</param>
    /// <returns><see langword="true" /> if should be serialized as attribute.</returns>
    internal static bool SerializeICollAsAtribute(PropertyInfo pi, object objectToSerialize)
    {
        if (objectToSerialize is not null &&
            SerializerMetadataCache.GetTypeInfo(objectToSerialize.GetType()).TryGetProperty(pi.Name, out PropertySerializationInfo propInfo))
        {
            return propInfo.SerializeICollAsAttribute;
        }

        return false;
    }

    /// <summary>
    /// Returns <see langword="true" /> if the object property is serializable.
    /// </summary>
    /// <param name="propertyName">Property name.</param>
    /// <param name="parent">Object that the property belongs to.</param>
    /// <returns><see langword="true" /> if property is serializable.</returns>
    internal bool IsSerializableContent(string propertyName, object parent)
    {
        if (_serializableContent.Length == 0 && _nonSerializableContent.Length == 0)
        {
            return true;
        }

        return IsSerializableContent(propertyName, GetObjectName(parent));
    }

    /// <summary>
    /// Returns <see langword="true" /> if the object property is serializable.
    /// </summary>
    /// <param name="propertyName">Property name.</param>
    /// <param name="ownerClassName">Owner class name.</param>
    /// <returns><see langword="true" /> if property is serializable.</returns>
    internal bool IsSerializableContent(string propertyName, string ownerClassName)
    {
        bool serializable = true;
        if (_serializableContent.Length > 0 || _nonSerializableContent.Length > 0)
        {
            // For serialzableClassFitType and serialzablePropertyFitType
            //  0 - undefined; 1 - '*'; 2 - 'Back*'; 3 - Exact

            // Check if property in this class is part of the serializable content
            serializable = IsPropertyInList(GetSerializableContentList(), ownerClassName, propertyName, out int serialzableClassFitType, out int serialzablePropertyFitType);

            // Check if property in this class is part of the NON serializable content
            if (serializable)
            {
                // For nonSerialzableClassFitType and nonSerialzablePropertyFitType
                //  0 - undefined; 1 - '*'; 2 - 'Back*'; 3 - Exact
                bool nonSerializable = IsPropertyInList(GetNonSerializableContentList(), ownerClassName, propertyName, out int nonSerialzableClassFitType, out int nonSerialzablePropertyFitType);

                // If property was found in non serializable content list - check the type priority
                // Priority order: Exact match, 'Back*' mask match, '*' all mask match
                if (nonSerializable)
                {
                    // Check priority
                    if (nonSerialzableClassFitType + nonSerialzablePropertyFitType >
                        serialzableClassFitType + serialzablePropertyFitType)
                    {
                        serializable = false;
                    }
                }
            }
        }

        return serializable;
    }

    /// <summary>
    /// Checks if property belongs is defined in the mask list.
    /// </summary>
    /// <param name="contentList">Array list of class/property items.</param>
    /// <param name="className">Class name.</param>
    /// <param name="propertyName">Property name.</param>
    /// <param name="classFitType">Return class mask fit type.</param>
    /// <param name="propertyFitType">Return property mask fit type.</param>
    /// <returns>True if property was found in the list.</returns>
    private static bool IsPropertyInList(List<ItemInfo> contentList, string className, string propertyName, out int classFitType, out int propertyFitType)
    {
        // Initialize result values
        classFitType = 0;
        propertyFitType = 0;

        if (contentList != null)
        {
            // Loop through all items in the list using step 2
            for (int itemIndex = 0; itemIndex < contentList.Count; itemIndex += 2)
            {
                // Initialize result values
                propertyFitType = 0;

                // Check if object class and property name match the mask
                if (NameMatchMask(contentList[itemIndex], className, out classFitType))
                {
                    if (NameMatchMask(contentList[itemIndex + 1], propertyName, out propertyFitType))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Compares class/property name with the specified mask
    /// </summary>
    /// <param name="itemInfo">Class/Property item information.</param>
    /// <param name="objectName">Class/Property name.</param>
    /// <param name="type">AxisName of matching. 0-No Match; 1-'*' any wild card; 2-'Back*' contain wild card; 3-exact match</param>
    /// <returns>True if name match the mask.</returns>
    private static bool NameMatchMask(ItemInfo itemInfo, string objectName, out int type)
    {
        // Initialize type
        type = 0;

        // Any class mask
        if (itemInfo.any)
        {
            type = 1;
            return true;
        }

        // Ends with class mask
        if (itemInfo.endsWith)
        {
            if (itemInfo.name.Length <= objectName.Length)
            {
                if (objectName.StartsWith(itemInfo.name, StringComparison.Ordinal))
                {
                    type = 2;
                    return true;
                }
            }
        }

        // Starts with class mask
        if (itemInfo.startsWith)
        {
            if (itemInfo.name.Length <= objectName.Length)
            {
                if (objectName.EndsWith(itemInfo.name, StringComparison.Ordinal))
                {
                    type = 2;
                    return true;
                }
            }
        }

        // Exact name is specified
        if (itemInfo.name == objectName)
        {
            type = 3;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Finds a converter by property descriptor.
    /// </summary>
    /// <param name="pd">Property descriptor.</param>
    /// <returns>A converter registered in TypeConverterAttribute or by property type</returns>
    internal static TypeConverter FindConverter(PropertyDescriptor pd)
    {
        return SerializerMetadataCache.ResolveConverter(pd);
    }

    /// <summary>
    /// Finds a converter by TypeConverterAttribute.
    /// </summary>
    /// <param name="attr">TypeConverterAttribute.</param>
    /// <returns>TypeConverter or <see langword="null" />.</returns>
    internal static TypeConverter FindConverterByType(TypeConverterAttribute attr)
    {
        return SerializerMetadataCache.FindConverterByTypeName(attr.ConverterTypeName);
    }

    #endregion Protected helper methods

    #region Serializable content list managment fields, methods and classes

    /// <summary>
    /// Stores information about content item (class or property)
    /// </summary>
    private sealed class ItemInfo
    {
        public string name = string.Empty;
        public bool any;
        /// <summary>
        /// Starts with class mask, then name.
        /// </summary>
        public bool startsWith;
        /// <summary>
        /// Name, then class mask.
        /// </summary>
        public bool endsWith;
    }

    // Storage for serializable content items
    private List<ItemInfo> serializableContentList;

    // Storage for non serializable content items
    private List<ItemInfo> nonSerializableContentList;

    /// <summary>
    /// Return serializable content list.
    /// </summary>
    /// <returns>Serializable content list.</returns>
    private List<ItemInfo> GetSerializableContentList()
    {
        if (serializableContentList == null)
        {
            serializableContentList = [];
            FillContentList(
                serializableContentList,
                (this.SerializableContent.Length > 0) ? this.SerializableContent : "*.*");
        }

        return serializableContentList;
    }

    /// <summary>
    /// Return non serializable content list.
    /// </summary>
    /// <returns>Non serializable content list.</returns>
    private List<ItemInfo> GetNonSerializableContentList()
    {
        if (nonSerializableContentList == null)
        {
            nonSerializableContentList = [];
            FillContentList(nonSerializableContentList, this.NonSerializableContent);
        }

        return nonSerializableContentList;
    }

    /// <summary>
    /// Fill content list from the string.
    /// </summary>
    /// <param name="list">Array list class.</param>
    /// <param name="content">Content string.</param>
    private static void FillContentList(List<ItemInfo> list, string content)
    {
        if (content.Length > 0)
        {
            string[] classPropertyPairs = content.Split(',');
            foreach (string item in classPropertyPairs)
            {
                // Create two content items: one for the class and one for the property
                ItemInfo classInfo = new ItemInfo();
                ItemInfo propertyInfo = new ItemInfo();

                // Find class and property name
                int pointIndex = item.IndexOf('.');
                if (pointIndex == -1)
                {
                    throw new ArgumentException(SR.ExceptionChartSerializerContentStringFormatInvalid);
                }

                classInfo.name = item.AsSpan(0, pointIndex).Trim().ToString();
                propertyInfo.name = item.AsSpan(pointIndex + 1).Trim().ToString();
                if (classInfo.name.Length == 0)
                {
                    throw new ArgumentException(SR.ExceptionChartSerializerClassNameUndefined);
                }

                if (propertyInfo.name.Length == 0)
                {
                    throw new ArgumentException(SR.ExceptionChartSerializerPropertyNameUndefined);
                }

                // Make sure property name do not have point character
                if (propertyInfo.name.IndexOf('.') != -1)
                {
                    throw new ArgumentException(SR.ExceptionChartSerializerContentStringFormatInvalid);
                }

                // Check for wildcards in names
                CheckWildCars(classInfo);
                CheckWildCars(propertyInfo);

                // Add class & property items into the array
                list.Add(classInfo);
                list.Add(propertyInfo);
            }
        }
    }

    /// <summary>
    /// Checks wildcards in the name of the item.
    /// Possible values:
    ///		"*"
    ///		"*Name"
    ///		"Name*"
    /// </summary>
    /// <param name="info">Item information class.</param>
    private static void CheckWildCars(ItemInfo info)
    {
        // Any class mask
        if (info.name == "*")
        {
            info.any = true;
        }

        // Ends with class mask
        else if (info.name[^1] == '*')
        {
            info.endsWith = true;
            info.name = info.name.TrimEnd('*');
        }

        // Starts with class mask
        else if (info.name[0] == '*')
        {
            info.startsWith = true;
            info.name = info.name.TrimStart('*');
        }
    }

    #endregion Serializable content list managment fields, methods and classes
}

/// <summary>
/// Utility class which serialize object using XML format
/// </summary>
internal class XmlFormatSerializer : SerializerBase
{
    #region Serialization public methods

    /// <summary>
    /// Serialize specified object into the stream.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="stream">The stream used to write the XML document.</param>

    internal void Serialize(object objectToSerialize, Stream stream)
    {
        Serialize(objectToSerialize, (object)stream);
    }

    /// <summary>
    /// Serialize specified object into the XML writer.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="xmlWriter">The XmlWriter used to write the XML document.</param>
    internal void Serialize(object objectToSerialize, XmlWriter xmlWriter)
    {
        Serialize(objectToSerialize, (object)xmlWriter);
    }

    /// <summary>
    /// Serialize specified object into the text writer.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="textWriter">The TextWriter used to write the XML document.</param>
    internal void Serialize(object objectToSerialize, TextWriter textWriter)
    {
        Serialize(objectToSerialize, (object)textWriter);
    }

    /// <summary>
    /// Serialize specified object into the file.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="fileName">The file name used to write the XML document.</param>
    internal void Serialize(object objectToSerialize, string fileName)
    {
        Serialize(objectToSerialize, (object)fileName);
    }

    #endregion Serialization public methods

    #region Serialization private methods

    private static readonly UTF8Encoding s_utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly XmlWriterSettings s_streamWriterSettings = new()
    {
        Indent = true,
        IndentChars = "  ",
        OmitXmlDeclaration = true,
        Encoding = s_utf8NoBom,
        CloseOutput = false
    };
    private static readonly XmlWriterSettings s_fileWriterSettings = new()
    {
        Indent = true,
        IndentChars = "  ",
        OmitXmlDeclaration = true,
        Encoding = s_utf8NoBom,
        CloseOutput = true
    };
    private static readonly XmlWriterSettings s_textWriterSettings = new()
    {
        Indent = true,
        IndentChars = "  ",
        OmitXmlDeclaration = false,
        CloseOutput = false
    };

    private const int TemplateNone = -2;
    private const int TemplateAll = -1;

    private readonly struct PendingElement
    {
        internal readonly string ElementName;
        internal readonly int TemplateIndex;

        internal PendingElement(string elementName, int templateIndex)
        {
            ElementName = elementName;
            TemplateIndex = templateIndex;
        }
    }

    private ref struct XmlWriteState
    {
        internal readonly XmlWriter Writer;
        internal char[] FormatBuffer;
        private PendingElement[] _pending;
        internal int PendingCount;

        internal XmlWriteState(XmlWriter writer)
        {
            Writer = writer;
            FormatBuffer = ArrayPool<char>.Shared.Rent(256);
            _pending = ArrayPool<PendingElement>.Shared.Rent(16);
            PendingCount = 0;
        }

        internal void PushPending(string elementName, int templateIndex)
        {
            if (PendingCount == _pending.Length)
            {
                PendingElement[] larger = ArrayPool<PendingElement>.Shared.Rent(_pending.Length * 2);
                Array.Copy(_pending, larger, PendingCount);
                ArrayPool<PendingElement>.Shared.Return(_pending, clearArray: true);
                _pending = larger;
            }

            _pending[PendingCount++] = new PendingElement(elementName, templateIndex);
        }

        internal void FlushPending()
        {
            int count = PendingCount;
            if (count == 0)
            {
                return;
            }

            PendingCount = 0;
            for (int i = 0; i < count; i++)
            {
                WriteStartWithTemplate(_pending[i].ElementName, _pending[i].TemplateIndex);
            }
        }

        internal void WriteStartWithTemplate(string elementName, int templateIndex)
        {
            Writer.WriteStartElement(elementName);
            if (templateIndex == TemplateAll)
            {
                Writer.WriteAttributeString("_Template_", "All");
            }
            else if (templateIndex >= 0)
            {
                if (templateIndex.TryFormat(FormatBuffer, out int written, default, CultureInfo.InvariantCulture))
                {
                    Writer.WriteStartAttribute("_Template_");
                    Writer.WriteChars(FormatBuffer, 0, written);
                    Writer.WriteEndAttribute();
                }
                else
                {
                    Writer.WriteAttributeString("_Template_", templateIndex.ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        internal void Dispose()
        {
            if (FormatBuffer is not null)
            {
                ArrayPool<char>.Shared.Return(FormatBuffer);
                FormatBuffer = null;
            }

            if (_pending is not null)
            {
                ArrayPool<PendingElement>.Shared.Return(_pending, clearArray: true);
                _pending = null;
            }
        }
    }

    /// <summary>
    /// Serialize specified object into different types of writers using XML format.
    /// Here is what is serialized in the object:
    ///	 - all public properties with Set and Get methods
    ///  - all public properties with Get method which derived from ICollection
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="writer">Defines the serialization destination. Can be Stream, TextWriter, XmlWriter or String (file name).</param>

    internal override void Serialize(object objectToSerialize, object writer)
    {
        // the possible writer types
        Stream stream = writer as Stream;
        TextWriter textWriter = writer as TextWriter;
        XmlWriter xmlWriter = writer as XmlWriter;
        string writerStr = writer as string;

        // Check input parameters
        if (objectToSerialize is null)
        {
            throw new ArgumentNullException(nameof(objectToSerialize));
        }

        if (writer is null)
        {
            throw new ArgumentNullException(nameof(writer));
        }

        if (stream is null && textWriter is null && xmlWriter is null && writerStr is null)
        {
            throw new ArgumentException(SR.ExceptionChartSerializerWriterObjectInvalid, nameof(writer));
        }

        // Stream directly to XmlWriter without building an intermediate XmlDocument
        if (stream is not null)
        {
            using (XmlWriter xw = XmlWriter.Create(stream, s_streamWriterSettings))
            {
                SerializeToXmlWriter(objectToSerialize, xw);
            }

            // Flush stream and seek to the beginning
            stream.Flush();
            stream.Seek(0, SeekOrigin.Begin);
            return;
        }

        if (writerStr is not null)
        {
            using XmlWriter xw = XmlWriter.Create(writerStr, s_fileWriterSettings);
            SerializeToXmlWriter(objectToSerialize, xw);
            return;
        }

        if (xmlWriter is not null)
        {
            if (xmlWriter.WriteState == WriteState.Start)
            {
                xmlWriter.WriteStartDocument();
            }

            SerializeToXmlWriter(objectToSerialize, xmlWriter);
            xmlWriter.Flush();
            return;
        }

        if (textWriter is not null)
        {
            using XmlWriter xw = XmlWriter.Create(textWriter, s_textWriterSettings);
            SerializeToXmlWriter(objectToSerialize, xw);
        }
    }

    private void SerializeToXmlWriter(object objectToSerialize, XmlWriter xmlWriter)
    {
        XmlWriteState state = new(xmlWriter);
        try
        {
            SerializeObjectCore(objectToSerialize, parent: null, GetObjectName(objectToSerialize), parentPropInfo: null, isRoot: true, TemplateNone, ref state);
        }
        finally
        {
            state.Dispose();
        }
    }

    private static readonly TypeSerializationInfo s_dataPointTypeInfo = SerializerMetadataCache.GetTypeInfo(typeof(DataPoint));

    private void SerializeObjectCore(
        object objectToSerialize,
        object parent,
        string elementName,
        PropertySerializationInfo parentPropInfo,
        bool isRoot,
        int templateIndex,
        ref XmlWriteState state)
    {
        // Check input parameters
        if (objectToSerialize is null)
        {
            return;
        }

        // Check if object should be serialized
        if (parentPropInfo is not null && parentPropInfo.IsHidden)
        {
            return;
        }

        // Check if object is a collection
        if (objectToSerialize is ICollection)
        {
            SerializeCollectionCore(objectToSerialize, elementName, isRoot, ref state);
            return;
        }

        // Resolve template metadata for collection items
        if (templateIndex == TemplateNone && this.IsTemplateMode && parent is IList parentList)
        {
            templateIndex = parentList.Count == 1 ? TemplateAll : parentList.IndexOf(objectToSerialize);
        }

        bool templateListItem = templateIndex != TemplateNone;
        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(objectToSerialize.GetType());

        bool elementOpened = false;
        if (isRoot)
        {
            state.WriteStartWithTemplate(elementName, templateIndex);
            elementOpened = true;
        }

        // Serialize attributes first so streaming XmlWriter writes attributes before child elements
        PropertySerializationInfo[] attrProps = typeInfo.XmlAttributeProperties;
        for (int i = 0; i < attrProps.Length; i++)
        {
            PropertySerializationInfo prop = attrProps[i];

            if (templateListItem && prop.IsNameProperty)
            {
                continue;
            }

            if (isRoot && prop.IsChartBasePropertyForRoot)
            {
                continue;
            }

            if (!IsSerializableContent(prop.Name, typeInfo.TypeName))
            {
                continue;
            }

            object propValue = prop.GetValue(objectToSerialize);
            if (propValue is null)
            {
                continue;
            }

            if (prop.HasDefaultValue)
            {
                if (propValue.Equals(prop.DefaultValue))
                {
                    continue;
                }
            }
            else if (!prop.ShouldSerialize(objectToSerialize))
            {
                continue;
            }

            if (!elementOpened)
            {
                state.FlushPending();
                state.WriteStartWithTemplate(elementName, templateIndex);
                elementOpened = true;
            }

            WriteXmlAttribute(prop.Name, propValue, prop, ref state);
        }

        // Serialize child collections and nested objects lazily
        PropertySerializationInfo[] childProps = typeInfo.XmlChildProperties;
        if (childProps.Length > 0)
        {
            int savedPendingCount = 0;
            if (!elementOpened)
            {
                savedPendingCount = state.PendingCount;
                state.PushPending(elementName, templateIndex);
            }

            for (int i = 0; i < childProps.Length; i++)
            {
                PropertySerializationInfo prop = childProps[i];

                if (templateListItem && prop.IsNameProperty)
                {
                    continue;
                }

                if (isRoot && prop.IsChartBasePropertyForRoot)
                {
                    continue;
                }

                if (!IsSerializableContent(prop.Name, typeInfo.TypeName))
                {
                    continue;
                }

                if (prop.IsCollection && !prop.SerializeICollAsAttribute)
                {
                    if (prop.ShouldSerialize(objectToSerialize))
                    {
                        SerializeCollectionCore(prop.GetValue(objectToSerialize), prop.Name, isRoot: false, ref state);
                    }
                }
                else
                {
                    SerializeObjectCore(prop.GetValue(objectToSerialize), objectToSerialize, prop.Name, prop, isRoot: false, TemplateNone, ref state);
                }
            }

            if (!elementOpened)
            {
                if (state.PendingCount <= savedPendingCount)
                {
                    elementOpened = true;
                }
                else
                {
                    state.PendingCount = savedPendingCount;
                }
            }
        }

        if (elementOpened)
        {
            state.Writer.WriteEndElement();
        }
    }

    private void SerializeCollectionCore(object objectToSerialize, string elementName, bool isRoot, ref XmlWriteState state)
    {
        if (objectToSerialize is not ICollection collection)
        {
            return;
        }

        if (!isRoot && collection.Count == 0)
        {
            return;
        }

        int savedPendingCount = 0;
        if (isRoot)
        {
            state.Writer.WriteStartElement(elementName);
        }
        else
        {
            savedPendingCount = state.PendingCount;
            state.PushPending(elementName, TemplateNone);
        }

        if (collection is DataPointCollection dataPoints)
        {
            string dpTypeName = s_dataPointTypeInfo.TypeName;
            bool serX = IsSerializableContent("XValue", dpTypeName);
            bool serY = IsSerializableContent("YValues", dpTypeName);
            bool serIsEmpty = IsSerializableContent("IsEmpty", dpTypeName);
            bool serCustom = IsSerializableContent("CustomProperties", dpTypeName);

            int count = dataPoints.Count;
            for (int i = 0; i < count; i++)
            {
                DataPoint dp = dataPoints[i];
                if (dp.GetType() == typeof(DataPoint))
                {
                    SerializeExactDataPoint(dp, serX, serY, serIsEmpty, serCustom, ref state);
                }
                else
                {
                    SerializeDataPoint(dp, ref state);
                }
            }
        }
        else if (collection is IList list)
        {
            bool isTemplateList = this.IsTemplateMode;
            int count = list.Count;
            for (int i = 0; i < count; i++)
            {
                object obj = list[i];
                if (obj is DataPoint dp)
                {
                    SerializeDataPoint(dp, ref state);
                    continue;
                }

                int itemTemplateIndex = isTemplateList ? (count == 1 ? TemplateAll : i) : TemplateNone;
                SerializeObjectCore(obj, objectToSerialize, GetObjectName(obj), parentPropInfo: null, isRoot: false, itemTemplateIndex, ref state);
            }
        }
        else
        {
            foreach (object obj in collection)
            {
                if (obj is DataPoint dp)
                {
                    SerializeDataPoint(dp, ref state);
                    continue;
                }

                SerializeObjectCore(obj, objectToSerialize, GetObjectName(obj), parentPropInfo: null, isRoot: false, TemplateNone, ref state);
            }
        }

        if (isRoot || state.PendingCount <= savedPendingCount)
        {
            state.Writer.WriteEndElement();
        }
        else
        {
            state.PendingCount = savedPendingCount;
        }
    }

    private void SerializeExactDataPoint(
        DataPoint dataPoint,
        bool serX,
        bool serY,
        bool serIsEmpty,
        bool serCustom,
        ref XmlWriteState state)
    {
        bool elementOpened = false;
        string dpTypeName = s_dataPointTypeInfo.TypeName;

        if (serX && dataPoint.XValue != 0d)
        {
            state.FlushPending();
            state.Writer.WriteStartElement(dpTypeName);
            elementOpened = true;
            WriteDoubleAttribute("XValue", dataPoint.XValue, ref state);
        }

        double[] yValues = dataPoint.YValues;
        if (serY && yValues is not null && yValues.Length > 0)
        {
            if (!elementOpened)
            {
                state.FlushPending();
                state.Writer.WriteStartElement(dpTypeName);
                elementOpened = true;
            }

            WriteDoubleArrayAttribute("YValues", yValues, ref state);
        }

        if (serIsEmpty && dataPoint.IsEmpty)
        {
            if (!elementOpened)
            {
                state.FlushPending();
                state.Writer.WriteStartElement(dpTypeName);
                elementOpened = true;
            }

            state.Writer.WriteAttributeString("IsEmpty", "True");
        }

        if (dataPoint.commonCustomProperties.Count > 0)
        {
            string[] propNames = SerializerMetadataCache.CommonCustomPropertyNames;
            PropertySerializationInfo[] propInfos = SerializerMetadataCache.DataPointCommonCustomProperties;
            foreach (KeyValuePair<CommonCustomProperties, object> entry in dataPoint.commonCustomProperties)
            {
                int keyIndex = (int)entry.Key;
                string propertyName = (uint)keyIndex < (uint)propNames.Length ? propNames[keyIndex] : null;
                propertyName ??= entry.Key.ToString();

                if (IsSerializableContent(propertyName, dpTypeName))
                {
                    if (!elementOpened)
                    {
                        state.FlushPending();
                        state.Writer.WriteStartElement(dpTypeName);
                        elementOpened = true;
                    }

                    PropertySerializationInfo propInfo = (uint)keyIndex < (uint)propInfos.Length ? propInfos[keyIndex] : null;
                    if (propInfo is null)
                    {
                        s_dataPointTypeInfo.TryGetProperty(propertyName, out propInfo);
                    }

                    WriteXmlAttribute(propertyName, entry.Value, propInfo, ref state);
                }
            }
        }

        if (serCustom && dataPoint.customProperties.Count > 0)
        {
            string customProperties = dataPoint.CustomProperties;
            if (!string.IsNullOrEmpty(customProperties))
            {
                if (!elementOpened)
                {
                    state.FlushPending();
                    state.Writer.WriteStartElement(dpTypeName);
                    elementOpened = true;
                }

                state.Writer.WriteAttributeString("CustomProperties", customProperties);
            }
        }

        if (elementOpened)
        {
            state.Writer.WriteEndElement();
        }
    }

    private void SerializeDataPoint(DataPoint dataPoint, ref XmlWriteState state)
    {
        Type pointType = dataPoint.GetType();
        if (pointType == typeof(DataPoint))
        {
            string dpTypeName = s_dataPointTypeInfo.TypeName;
            SerializeExactDataPoint(
                dataPoint,
                IsSerializableContent("XValue", dpTypeName),
                IsSerializableContent("YValues", dpTypeName),
                IsSerializableContent("IsEmpty", dpTypeName),
                IsSerializableContent("CustomProperties", dpTypeName),
                ref state);
            return;
        }

        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(pointType);
        bool elementOpened = false;

        if (dataPoint.XValue != 0d && IsSerializableContent("XValue", typeInfo.TypeName))
        {
            state.FlushPending();
            state.Writer.WriteStartElement(typeInfo.TypeName);
            elementOpened = true;
            typeInfo.TryGetProperty("XValue", out PropertySerializationInfo xProp);
            if (xProp is not null && xProp.FastValueKind == FastXmlValueKind.Double)
            {
                WriteDoubleAttribute("XValue", dataPoint.XValue, ref state);
            }
            else
            {
                WriteXmlAttribute("XValue", dataPoint.XValue, xProp, ref state);
            }
        }

        double[] yValues = dataPoint.YValues;
        if (yValues is not null && yValues.Length > 0 && IsSerializableContent("YValues", typeInfo.TypeName))
        {
            if (!elementOpened)
            {
                state.FlushPending();
                state.Writer.WriteStartElement(typeInfo.TypeName);
                elementOpened = true;
            }

            typeInfo.TryGetProperty("YValues", out PropertySerializationInfo yProp);
            if (yProp is not null && yProp.FastValueKind == FastXmlValueKind.DoubleArray)
            {
                WriteDoubleArrayAttribute("YValues", yValues, ref state);
            }
            else
            {
                WriteXmlAttribute("YValues", yValues, yProp, ref state);
            }
        }

        if (dataPoint.IsEmpty && IsSerializableContent("IsEmpty", typeInfo.TypeName))
        {
            if (!elementOpened)
            {
                state.FlushPending();
                state.Writer.WriteStartElement(typeInfo.TypeName);
                elementOpened = true;
            }

            typeInfo.TryGetProperty("IsEmpty", out PropertySerializationInfo emptyProp);
            if (emptyProp is not null && emptyProp.FastValueKind == FastXmlValueKind.Boolean)
            {
                state.Writer.WriteAttributeString("IsEmpty", "True");
            }
            else
            {
                WriteXmlAttribute("IsEmpty", dataPoint.isEmptyPoint, emptyProp, ref state);
            }
        }

        if (dataPoint.commonCustomProperties.Count > 0)
        {
            string[] propNames = SerializerMetadataCache.CommonCustomPropertyNames;
            foreach (KeyValuePair<CommonCustomProperties, object> entry in dataPoint.commonCustomProperties)
            {
                int keyIndex = (int)entry.Key;
                string propertyName = (uint)keyIndex < (uint)propNames.Length ? propNames[keyIndex] : null;
                propertyName ??= entry.Key.ToString();

                if (IsSerializableContent(propertyName, typeInfo.TypeName))
                {
                    if (!elementOpened)
                    {
                        state.FlushPending();
                        state.Writer.WriteStartElement(typeInfo.TypeName);
                        elementOpened = true;
                    }

                    typeInfo.TryGetProperty(propertyName, out PropertySerializationInfo propInfo);
                    WriteXmlAttribute(propertyName, entry.Value, propInfo, ref state);
                }
            }
        }

        if (dataPoint.customProperties.Count > 0 && IsSerializableContent("CustomProperties", typeInfo.TypeName))
        {
            string customProperties = dataPoint.CustomProperties;
            if (!string.IsNullOrEmpty(customProperties))
            {
                if (!elementOpened)
                {
                    state.FlushPending();
                    state.Writer.WriteStartElement(typeInfo.TypeName);
                    elementOpened = true;
                }

                typeInfo.TryGetProperty("CustomProperties", out PropertySerializationInfo customProp);
                WriteXmlAttribute("CustomProperties", customProperties, customProp, ref state);
            }
        }

        if (elementOpened)
        {
            state.Writer.WriteEndElement();
        }
    }

    private static void WriteXmlAttribute(string name, object value, PropertySerializationInfo propInfo, ref XmlWriteState state)
    {
        if (value is null)
        {
            state.Writer.WriteAttributeString(name, string.Empty);
            return;
        }

        FastXmlValueKind kind = propInfo is not null ? propInfo.FastValueKind : FastXmlValueKind.None;
        switch (kind)
        {
            case FastXmlValueKind.String:
                state.Writer.WriteAttributeString(name, (string)value);
                return;

            case FastXmlValueKind.Boolean:
                state.Writer.WriteAttributeString(name, (bool)value ? "True" : "False");
                return;

            case FastXmlValueKind.Int32:
                WriteInt32Attribute(name, (int)value, ref state);
                return;

            case FastXmlValueKind.Double:
                WriteDoubleAttribute(name, (double)value, ref state);
                return;

            case FastXmlValueKind.Single:
                WriteSingleAttribute(name, (float)value, ref state);
                return;

            case FastXmlValueKind.DoubleArray:
                WriteDoubleArrayAttribute(name, (double[])value, ref state);
                return;

            case FastXmlValueKind.Color:
                WriteColorAttribute(name, (Color)value, ref state);
                return;

            case FastXmlValueKind.ColorArray:
                state.Writer.WriteAttributeString(name, ColorArrayConverter.ColorArrayToString((Color[])value));
                return;

            case FastXmlValueKind.Font:
                state.Writer.WriteAttributeString(name, FontToString((Font)value));
                return;

            case FastXmlValueKind.Image:
                state.Writer.WriteAttributeString(name, ImageToString((Image)value));
                return;
        }

        // Handle runtime Color without allocating a string even when propInfo is missing or generic
        if (value is Color runtimeColor)
        {
            WriteColorAttribute(name, runtimeColor, ref state);
            return;
        }

        state.Writer.WriteAttributeString(name, GetXmlValue(value, propInfo));
    }

    private static void WriteInt32Attribute(string name, int value, ref XmlWriteState state)
    {
        if (value.TryFormat(state.FormatBuffer, out int written, default, CultureInfo.InvariantCulture))
        {
            state.Writer.WriteStartAttribute(name);
            state.Writer.WriteChars(state.FormatBuffer, 0, written);
            state.Writer.WriteEndAttribute();
        }
        else
        {
            state.Writer.WriteAttributeString(name, value.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void WriteDoubleAttribute(string name, double value, ref XmlWriteState state)
    {
        if (value.TryFormat(state.FormatBuffer, out int written, default, CultureInfo.InvariantCulture))
        {
            state.Writer.WriteStartAttribute(name);
            state.Writer.WriteChars(state.FormatBuffer, 0, written);
            state.Writer.WriteEndAttribute();
        }
        else
        {
            state.Writer.WriteAttributeString(name, value.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void WriteSingleAttribute(string name, float value, ref XmlWriteState state)
    {
        if (value.TryFormat(state.FormatBuffer, out int written, default, CultureInfo.InvariantCulture))
        {
            state.Writer.WriteStartAttribute(name);
            state.Writer.WriteChars(state.FormatBuffer, 0, written);
            state.Writer.WriteEndAttribute();
        }
        else
        {
            state.Writer.WriteAttributeString(name, value.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void WriteColorAttribute(string name, Color color, ref XmlWriteState state)
    {
        if (color.IsEmpty)
        {
            state.Writer.WriteAttributeString(name, string.Empty);
        }
        else if (color.IsNamedColor)
        {
            state.Writer.WriteAttributeString(name, color.Name);
        }
        else
        {
            int written = ColorArrayConverter.FormatArgbColor(color, state.FormatBuffer);
            state.Writer.WriteStartAttribute(name);
            state.Writer.WriteChars(state.FormatBuffer, 0, written);
            state.Writer.WriteEndAttribute();
        }
    }

    private static void WriteDoubleArrayAttribute(string name, double[] values, ref XmlWriteState state)
    {
        XmlWriter writer = state.Writer;
        writer.WriteStartAttribute(name);
        if (values is not null && values.Length > 0)
        {
            char[] buffer = state.FormatBuffer;
            int pos = 0;
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0)
                {
                    if (pos >= buffer.Length)
                    {
                        writer.WriteChars(buffer, 0, pos);
                        pos = 0;
                    }

                    buffer[pos++] = ',';
                }

                if (values[i].TryFormat(buffer.AsSpan(pos), out int written, default, CultureInfo.InvariantCulture))
                {
                    pos += written;
                }
                else
                {
                    if (pos > 0)
                    {
                        writer.WriteChars(buffer, 0, pos);
                        pos = 0;
                    }

                    if (values[i].TryFormat(buffer, out written, default, CultureInfo.InvariantCulture))
                    {
                        pos = written;
                    }
                    else
                    {
                        writer.WriteString(values[i].ToString(CultureInfo.InvariantCulture));
                    }
                }
            }

            if (pos > 0)
            {
                writer.WriteChars(buffer, 0, pos);
            }
        }

        writer.WriteEndAttribute();
    }

    /// <summary>
    /// Converts object value into the string.
    /// </summary>
    /// <param name="obj">Object to convert.</param>
    /// <param name="parent">Object parent.</param>
    /// <param name="elementName">Object name.</param>
    /// <returns>Object value as string.</returns>
    protected static string GetXmlValue(object obj, object parent, string elementName)
    {
        PropertySerializationInfo propInfo = null;
        if (parent is not null)
        {
            SerializerMetadataCache.GetTypeInfo(parent.GetType()).TryGetProperty(elementName, out propInfo);
        }

        return GetXmlValue(obj, propInfo);
    }

    private static string GetXmlValue(object obj, PropertySerializationInfo propInfo)
    {
        if (obj is string objStr)
        {
            return objStr;
        }

        if (obj is Font font)
        {
            return FontToString(font);
        }

        if (obj is Color)
        {
            return colorConverter.ConvertToString(null, CultureInfo.InvariantCulture, obj);
        }

        if (obj is Color[] colors)
        {
            return ColorArrayConverter.ColorArrayToString(colors);
        }

        if (obj is Image image)
        {
            return ImageToString(image);
        }

        // Look for the converter set with the attribute
        if (propInfo is not null && propInfo.CanConvertToString)
        {
            return propInfo.Converter.ConvertToString(null, CultureInfo.InvariantCulture, obj);
        }

        // Try using default string conversion
        return obj.ToString();
    }

    #endregion Serialization private methods

    #region Deserialization public methods

    /// <summary>
    /// Deserialize specified object from the stream.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="stream">The stream used to read the XML document from.</param>
    internal void Deserialize(object objectToDeserialize, Stream stream)
    {
        Deserialize(objectToDeserialize, (object)stream);
    }

    /// <summary>
    /// Deserialize specified object from the XML reader.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="xmlReader">The XmlReader used to read the XML document from.</param>
    internal void Deserialize(object objectToDeserialize, XmlReader xmlReader)
    {
        Deserialize(objectToDeserialize, (object)xmlReader);
    }

    /// <summary>
    /// Deserialize specified object from the text reader.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="textReader">The TextReader used to write the XML document from.</param>
    internal void Deserialize(object objectToDeserialize, TextReader textReader)
    {
        Deserialize(objectToDeserialize, (object)textReader);
    }

    /// <summary>
    /// Deserialize specified object from the file.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="fileName">The file name used to read the XML document from.</param>
    internal void Deserialize(object objectToDeserialize, string fileName)
    {
        Deserialize(objectToDeserialize, (object)fileName);
    }

    #endregion Deserialization public methods

    #region Deserialization private methods

    /// <summary>
    /// Deserialize object from different types of readers using XML format.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="reader">Defines the deserialization data source. Can be Stream, TextReader, XmlReader or String (file name).</param>
    internal override void Deserialize(object objectToDeserialize, object reader)
    {
        // the four possible types of readers
        Stream stream = reader as Stream;
        TextReader textReader = reader as TextReader;
        XmlReader xmlReader = reader as XmlReader;
        string readerStr = reader as string;

        // Check input parameters
        if (objectToDeserialize == null)
        {
            throw new ArgumentNullException(nameof(objectToDeserialize));
        }

        if (reader == null)
        {
            throw new ArgumentNullException(nameof(reader));
        }

        if (stream == null && textReader == null && xmlReader == null && readerStr == null)
        {
            throw new ArgumentException(SR.ExceptionChartSerializerReaderObjectInvalid, nameof(reader));
        }

        // Create XML document
        XmlDocument xmlDocument = new XmlDocument();
        XmlReader xmlBaseReader = null;
        try
        {
            // process files without DTD
            XmlReaderSettings settings = new XmlReaderSettings();
            settings.DtdProcessing = DtdProcessing.Prohibit; //don't allow DTD
            // Load XML document from the reader
            if (stream != null)
            {
                xmlBaseReader = XmlReader.Create(stream, settings);
            }

            if (readerStr != null)
            {
                xmlBaseReader = XmlReader.Create(readerStr, settings);
            }

            if (xmlReader != null)
            {
                xmlBaseReader = XmlReader.Create(xmlReader, settings);
            }

            if (textReader != null)
            {
                xmlBaseReader = XmlReader.Create(textReader, settings);
            }

            xmlDocument.Load(xmlBaseReader);

            // Reset properties of the root object
            if (IsResetWhenLoading)
            {
                ResetObjectProperties(objectToDeserialize);
            }

            // Deserialize object
            DeserializeObject(objectToDeserialize, null, GetObjectName(objectToDeserialize), xmlDocument.DocumentElement, xmlDocument);
        }
        finally
        {
            xmlBaseReader?.Dispose();
        }
    }

    /// <summary>
    /// Deserialize object from the XML format.
    /// Method is called recursively to deserialize child objects.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="parent">Parent of the deserialized object.</param>
    /// <param name="elementName">Object element name.</param>
    /// <param name="xmlParentNode">The XmlNode of the parent object to deserialize the data from.</param>
    /// <param name="xmlDocument">The XmlDocument the parent node belongs to.</param>
    /// <returns>Number of properties set.</returns>
    internal virtual int DeserializeObject(object objectToDeserialize, object parent, string elementName, XmlNode xmlParentNode, XmlDocument xmlDocument)
    {
        int setPropertiesNumber = 0;

        // Check input parameters
        if (objectToDeserialize == null)
        {
            return setPropertiesNumber;
        }

        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(objectToDeserialize.GetType());

        // Loop through all node properties
        foreach (XmlAttribute attr in xmlParentNode.Attributes)
        {
            // Skip template collection item attribute
            if (attr.Name == "_Template_")
            {
                continue;
            }

            // Check if this property is serializable content
            if (IsSerializableContent(attr.Name, typeInfo.TypeName))
            {
                SetXmlValue(objectToDeserialize, typeInfo, attr.Name, attr.Value);
                ++setPropertiesNumber;
            }
        }

        // Read template data into the collection
        IList list = objectToDeserialize as IList;

        if (this.IsTemplateMode &&
            list != null &&
            xmlParentNode.FirstChild.Attributes["_Template_"] != null)
        {
            // Loop through all items in collection
            int itemIndex = 0;
            foreach (object listItem in list)
            {
                // Find XML node appropriate for the item from the collection
                XmlNode listItemNode = null;

                // Loop through all child nodes
                foreach (XmlNode childNode in xmlParentNode.ChildNodes)
                {
                    string templateString = childNode.Attributes["_Template_"].Value;
                    if (!string.IsNullOrEmpty(templateString))
                    {
                        if (templateString == "All")
                        {
                            listItemNode = childNode;
                            break;
                        }
                        else
                        {
                            // If there is more items in collection than XML node in template
                            // apply items in a loop
                            int loopItemIndex = itemIndex;
                            while (loopItemIndex > xmlParentNode.ChildNodes.Count - 1)
                            {
                                loopItemIndex -= xmlParentNode.ChildNodes.Count;
                            }

                            // Convert attribute value to index
                            int nodeIndex = int.Parse(templateString, CultureInfo.InvariantCulture);
                            if (nodeIndex == loopItemIndex)
                            {
                                listItemNode = childNode;
                                break;
                            }
                        }
                    }
                }

                // Load data from the node
                if (listItemNode != null)
                {
                    // Load object data
                    DeserializeObject(listItem, objectToDeserialize, string.Empty, listItemNode, xmlDocument);
                }

                // Increase item index
                ++itemIndex;
            }

            // No futher loading required
            return 0;
        }

        // Loop through all child elements
        int listItemIndex = 0;
        foreach (XmlNode childNode in xmlParentNode.ChildNodes)
        {
            // Special handling for the collections
            // Bug VSTS #235707 - The collections IsSerializableContent are already checked as a property in the else statement.
            if (list != null)
            {
                // Create new item object
                string itemName = null;
                if (childNode.Attributes["Name"] != null)
                {
                    itemName = childNode.Attributes["Name"].Value;
                }

                bool reusedObject = false;
                object listItem = GetListNewItem(list, childNode.Name, ref itemName, ref reusedObject);

                // Deserialize list item object
                int itemSetProperties = DeserializeObject(listItem, objectToDeserialize, string.Empty, childNode, xmlDocument);
                setPropertiesNumber += itemSetProperties;

                // Add item object into the list
                if (itemSetProperties > 0 || reusedObject)
                {
                    list.Insert(listItemIndex++, listItem);
                }
            }
            else
            {
                // Check if this property is serializable content
                if (IsSerializableContent(childNode.Name, typeInfo.TypeName))
                {
                    // Deserialize the property using cached property metadata
                    if (typeInfo.TryGetProperty(childNode.Name, out PropertySerializationInfo propInfo) && propInfo.PropertyDescriptor is not null)
                    {
                        object innerObject = propInfo.GetValue(objectToDeserialize);

                        // Deserialize list item object
                        setPropertiesNumber += DeserializeObject(innerObject, objectToDeserialize, childNode.Name, childNode, xmlDocument);
                    }
                    else if (!IsUnknownAttributeIgnored)
                    {
                        throw new InvalidOperationException(SR.ExceptionChartSerializerPropertyNameUnknown(childNode.Name, objectToDeserialize.GetType().ToString()));
                    }
                }
            }
        }

        return setPropertiesNumber;
    }

    /// <summary>
    /// Sets a property of an object using name and value as string.
    /// </summary>
    /// <param name="obj">Object to set.</param>
    /// <param name="typeInfo">Cached metadata for <paramref name="obj"/>.</param>
    /// <param name="attrName">Attribute (property) name.</param>
    /// <param name="attrValue">Object value.</param>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "<Pending>")]
    private void SetXmlValue(object obj, TypeSerializationInfo typeInfo, string attrName, string attrValue)
    {
        if (typeInfo.TryGetProperty(attrName, out PropertySerializationInfo propInfo))
        {
            // Convert string to object value
            object objValue = attrValue;

            if (propInfo.PropertyType == typeof(string))
            {
                objValue = attrValue;
            }
            else if (propInfo.PropertyType == typeof(Font))
            {
                objValue = FontFromString(attrValue);
            }
            else if (propInfo.PropertyType == typeof(Color))
            {
                objValue = (Color)colorConverter.ConvertFromString(null, CultureInfo.InvariantCulture, attrValue);
            }
            else if (propInfo.PropertyType == typeof(Image))
            {
                objValue = ImageFromString(attrValue);
            }
            else if (propInfo.CanConvertFromString)
            {
                objValue = propInfo.Converter.ConvertFromString(null, CultureInfo.InvariantCulture, attrValue);
            }

            // Set object value
            propInfo.SetValue(obj, objValue);
        }
        else if (!IsUnknownAttributeIgnored)
        {
            throw new InvalidOperationException(SR.ExceptionChartSerializerPropertyNameUnknown(attrName, obj.GetType().ToString()));
        }
    }

    #endregion Deserialization private methods
}

/// <summary>
/// Utility class which serialize object using binary format
/// </summary>
internal class BinaryFormatSerializer : SerializerBase
{
    #region Serialization methods

    /// <summary>
    /// Serialize specified object into the destination using binary format.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="destination">Serialization destination.</param>
    internal override void Serialize(object objectToSerialize, object destination)
    {
        // Check input parameters
        if (objectToSerialize == null)
        {
            throw new ArgumentNullException(nameof(objectToSerialize));
        }

        if (destination == null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        if (destination is string destinationStr)
        {
            Serialize(objectToSerialize, destinationStr);
            return;
        }

        if (destination is Stream stream)
        {
            Serialize(objectToSerialize, stream);
            return;
        }

        if (destination is BinaryWriter binaryWriter)
        {
            Serialize(objectToSerialize, binaryWriter);
            return;
        }

        throw new ArgumentException(SR.ExceptionChartSerializerDestinationObjectInvalid, nameof(destination));
    }

    /// <summary>
    /// Serialize specified object into the file using binary format.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="fileName">File name to serialize the data in.</param>
    internal void Serialize(object objectToSerialize, string fileName)
    {
        using FileStream stream = new FileStream(fileName, FileMode.Create);
        using BinaryWriter binaryWriter = new BinaryWriter(stream);
        Serialize(objectToSerialize, binaryWriter);
    }

    /// <summary>
    /// Serialize specified object into the stream using binary format.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="stream">Defines the serialization destination.</param>
    internal void Serialize(object objectToSerialize, Stream stream)
    {
        using BinaryWriter binaryWriter = new BinaryWriter(stream);
        Serialize(objectToSerialize, binaryWriter);
    }

    /// <summary>
    /// Serialize specified object into different types of writers using binary format.
    /// Here is what is serialized in the object:
    ///	 - all public properties with Set and Get methods
    ///  - all public properties with Get method which derived from ICollection
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="writer">Defines the serialization destination.</param>
    internal void Serialize(object objectToSerialize, BinaryWriter writer)
    {
        // Check input parameters
        if (objectToSerialize is null)
        {
            throw new ArgumentNullException(nameof(objectToSerialize));
        }

        if (writer is null)
        {
            throw new ArgumentNullException(nameof(writer));
        }

        // Write bnary format header into the stream, which consist of 15 characters
        char[] header = ['D', 'C', 'B', 'F', '4', '0', '0', '\0', '\0', '\0', '\0', '\0', '\0', '\0', '\0'];
        writer.Write(header);

        // Serialize object
        SerializeObject(objectToSerialize, null, GetObjectName(objectToSerialize), writer);

        // Flush the writer stream
        writer.Flush();

        // Reset stream position
        writer.Seek(0, SeekOrigin.Begin);
    }

    private static readonly TypeSerializationInfo s_dataPointTypeInfo = SerializerMetadataCache.GetTypeInfo(typeof(DataPoint));
    private static readonly short s_dataPointTypeHash = GetStringHashCode(s_dataPointTypeInfo.TypeName);
    private static readonly PropertySerializationInfo s_dpXValueProp = s_dataPointTypeInfo.TryGetProperty("XValue", out PropertySerializationInfo p) ? p : null;
    private static readonly PropertySerializationInfo s_dpYValuesProp = s_dataPointTypeInfo.TryGetProperty("YValues", out PropertySerializationInfo p) ? p : null;
    private static readonly PropertySerializationInfo s_dpIsEmptyProp = s_dataPointTypeInfo.TryGetProperty("IsEmpty", out PropertySerializationInfo p) ? p : null;
    private static readonly PropertySerializationInfo s_dpCustomPropertiesProp = s_dataPointTypeInfo.TryGetProperty("CustomProperties", out PropertySerializationInfo p) ? p : null;

    /// <summary>
    /// Serialize specified object into the binary format.
    /// Method is called recursively to serialize child objects.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="parent">Parent of the serialized object.</param>
    /// <param name="elementName">Object element name.</param>
    /// <param name="writer">Binary writer object.</param>
    internal virtual void SerializeObject(object objectToSerialize, object parent, string elementName, BinaryWriter writer)
    {
        PropertySerializationInfo parentPropInfo = null;
        if (parent is not null)
        {
            SerializerMetadataCache.GetTypeInfo(parent.GetType()).TryGetProperty(elementName, out parentPropInfo);
        }

        SerializeObjectCore(objectToSerialize, parent, elementName, parentPropInfo, writer);
    }

    private void SerializeObjectCore(object objectToSerialize, object parent, string elementName, PropertySerializationInfo parentPropInfo, BinaryWriter writer)
    {
        // Check input parameters
        if (objectToSerialize is null)
        {
            return;
        }

        // Check if object should be serialized
        if (parentPropInfo is not null && parentPropInfo.IsHidden)
        {
            return;
        }

        // Check if object is a collection
        if (objectToSerialize is ICollection)
        {
            // Serialize collection
            SerializeCollection(objectToSerialize, elementName, writer);
            return;
        }

        // Write object ID (hash of the name) into the writer
        writer.Write(parentPropInfo is not null ? parentPropInfo.NameHash : GetStringHashCode(elementName));

        // Remember position where object data is started
        long elementStartPosition = writer.Seek(0, SeekOrigin.Current);

        // Retrieve cached properties metadata of the object
        List<string> propNamesList = null;
#if DEBUG
        propNamesList = [];
#endif
        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(objectToSerialize.GetType());
        bool isRoot = parent is null;
        foreach (PropertySerializationInfo prop in typeInfo.Properties)
        {
            // Skip inherited properties from the root object
            if (isRoot && prop.IsChartBasePropertyForRoot)
            {
                continue;
            }

            // Serialize collection
            if (prop.IsCollection && !prop.SerializeICollAsAttribute)
            {
                bool serialize = IsSerializableContent(prop.Name, typeInfo.TypeName) &&
                    !prop.IsHidden &&
                    prop.ShouldSerialize(objectToSerialize);

                // Serialize collection
                if (serialize)
                {
                    propNamesList?.Add(prop.Name);
                    SerializeCollection(prop.GetValue(objectToSerialize), prop.Name, writer);
                }
            }

            // Serialize public properties with Get and Set methods
            else if (prop.CanRead && prop.CanWrite)
            {
                // Skip indexes
                if (prop.IsItemName)
                {
                    continue;
                }

                // Check if this property is serializable content
                if (IsSerializableContent(prop.Name, typeInfo.TypeName))
                {
                    // Check if an object should be serialized as a property or as a class
                    if (prop.ShouldSerializeAsAttribute)
                    {
                        // Serialize property
                        SerializePropertyCore(prop.GetValue(objectToSerialize), objectToSerialize, prop, writer);
                    }
                    else
                    {
                        // Serialize inner object
                        SerializeObjectCore(prop.GetValue(objectToSerialize), objectToSerialize, prop.Name, prop, writer);
                    }
                }

                propNamesList?.Add(prop.Name);
            }
        }

        // Check that all properties have unique IDs only in DEBUG
        CheckPropertiesID(propNamesList);

        // If position of the writer did not change - nothing was written
        if (writer.Seek(0, SeekOrigin.Current) == elementStartPosition)
        {
            // Remove object ID from the stream
            writer.Seek(-2, SeekOrigin.Current);
            writer.Write((short)0);
            writer.Seek(-2, SeekOrigin.Current);
        }
        else
        {
            // Write the end objectTag
            writer.Write((short)0);
        }
    }

    /// <summary>
    /// Serializes an exact <see cref="DataPoint" /> instance without boxing primitive properties or calling <c>Seek</c>.
    /// </summary>
    private void SerializeExactDataPoint(
        DataPoint dataPoint,
        bool serX,
        bool serY,
        bool serIsEmpty,
        bool serCustom,
        BinaryWriter writer)
    {
        bool started = false;

        if (serX && dataPoint.XValue != 0d)
        {
            writer.Write(s_dataPointTypeHash);
            started = true;
            writer.Write(s_dpXValueProp.NameHash);
            writer.Write(dataPoint.XValue);
        }

        double[] yValues = dataPoint.YValues;
        if (serY && yValues is not null && yValues.Length > 0)
        {
            if (!started)
            {
                writer.Write(s_dataPointTypeHash);
                started = true;
            }

            writer.Write(s_dpYValuesProp.NameHash);
            writer.Write(yValues.Length);
            for (int i = 0; i < yValues.Length; i++)
            {
                writer.Write(yValues[i]);
            }
        }

        if (serIsEmpty && dataPoint.IsEmpty)
        {
            if (!started)
            {
                writer.Write(s_dataPointTypeHash);
                started = true;
            }

            writer.Write(s_dpIsEmptyProp.NameHash);
            writer.Write(true);
        }

        if (dataPoint.commonCustomProperties.Count > 0)
        {
            string dpTypeName = s_dataPointTypeInfo.TypeName;
            string[] propNames = SerializerMetadataCache.CommonCustomPropertyNames;
            PropertySerializationInfo[] propInfos = SerializerMetadataCache.DataPointCommonCustomProperties;
            foreach (KeyValuePair<CommonCustomProperties, object> entry in dataPoint.commonCustomProperties)
            {
                int keyIndex = (int)entry.Key;
                string propertyName = (uint)keyIndex < (uint)propNames.Length ? propNames[keyIndex] : null;
                propertyName ??= entry.Key.ToString();

                if (IsSerializableContent(propertyName, dpTypeName))
                {
                    PropertySerializationInfo propInfo = (uint)keyIndex < (uint)propInfos.Length ? propInfos[keyIndex] : null;
                    if (propInfo is null)
                    {
                        s_dataPointTypeInfo.TryGetProperty(propertyName, out propInfo);
                    }

                    if (!ShouldWritePropertyValue(entry.Value, dataPoint, propInfo))
                    {
                        continue;
                    }

                    if (!started)
                    {
                        writer.Write(s_dataPointTypeHash);
                        started = true;
                    }

                    if (propInfo is not null)
                    {
                        WritePropertyValue(entry.Value, propInfo.NameHash, writer);
                    }
                    else
                    {
                        WritePropertyValue(entry.Value, propertyName, writer);
                    }
                }
            }
        }

        if (serCustom && dataPoint.customProperties.Count > 0)
        {
            string customProperties = dataPoint.CustomProperties;
            if (!string.IsNullOrEmpty(customProperties))
            {
                if (!started)
                {
                    writer.Write(s_dataPointTypeHash);
                    started = true;
                }

                writer.Write(s_dpCustomPropertiesProp.NameHash);
                writer.Write(customProperties);
            }
        }

        if (started)
        {
            writer.Write((short)0);
        }
    }

    private static bool ShouldWritePropertyValue(object value, object parent, PropertySerializationInfo propInfo)
    {
        if (value is null || parent is null)
        {
            return false;
        }

        if (propInfo is not null)
        {
            if (propInfo.HasDefaultValue)
            {
                if (value.Equals(propInfo.DefaultValue))
                {
                    return false;
                }
            }
            else if (!propInfo.ShouldSerialize(parent))
            {
                return false;
            }

            if (propInfo.IsHidden)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Serializes the data point.
    /// </summary>
    /// <param name="objectToSerialize">The object to serialize.</param>
    /// <param name="elementName">Name of the element.</param>
    /// <param name="writer">The writer.</param>
    private void SerializeDataPoint(object objectToSerialize, string elementName, BinaryWriter writer)
    {
        Type pointType = objectToSerialize.GetType();
        if (pointType == typeof(DataPoint))
        {
            string dpTypeName = s_dataPointTypeInfo.TypeName;
            SerializeExactDataPoint(
                (DataPoint)objectToSerialize,
                IsSerializableContent("XValue", dpTypeName),
                IsSerializableContent("YValues", dpTypeName),
                IsSerializableContent("IsEmpty", dpTypeName),
                IsSerializableContent("CustomProperties", dpTypeName),
                writer);
            return;
        }

        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(pointType);

        // Write object ID (hash of the name) into the writer
        writer.Write(GetStringHashCode(elementName));
        // Remember position where object data is started
        long elementStartPosition = writer.Seek(0, SeekOrigin.Current);

        DataPoint dataPoint = (DataPoint)objectToSerialize;
        if (dataPoint.XValue != 0d && IsSerializableContent("XValue", typeInfo.TypeName))
        {
            typeInfo.TryGetProperty("XValue", out PropertySerializationInfo xProp);
            SerializePropertyCore(dataPoint.XValue, dataPoint, xProp, "XValue", writer);
        }

        double[] yValues = dataPoint.YValues;
        if (yValues is not null && yValues.Length > 0 && IsSerializableContent("YValues", typeInfo.TypeName))
        {
            typeInfo.TryGetProperty("YValues", out PropertySerializationInfo yProp);
            SerializePropertyCore(yValues, dataPoint, yProp, "YValues", writer);
        }

        if (dataPoint.IsEmpty && IsSerializableContent("IsEmpty", typeInfo.TypeName))
        {
            typeInfo.TryGetProperty("IsEmpty", out PropertySerializationInfo emptyProp);
            SerializePropertyCore(dataPoint.IsEmpty, dataPoint, emptyProp, "IsEmpty", writer);
        }

        if (dataPoint.commonCustomProperties.Count > 0)
        {
            string[] propNames = SerializerMetadataCache.CommonCustomPropertyNames;
            foreach (KeyValuePair<CommonCustomProperties, object> entry in dataPoint.commonCustomProperties)
            {
                int keyIndex = (int)entry.Key;
                string propertyName = (uint)keyIndex < (uint)propNames.Length ? propNames[keyIndex] : null;
                propertyName ??= entry.Key.ToString();
                if (IsSerializableContent(propertyName, typeInfo.TypeName))
                {
                    typeInfo.TryGetProperty(propertyName, out PropertySerializationInfo propInfo);
                    SerializePropertyCore(entry.Value, dataPoint, propInfo, propertyName, writer);
                }
            }
        }

        if (dataPoint.customProperties.Count > 0 && IsSerializableContent("CustomProperties", typeInfo.TypeName))
        {
            string customProperties = dataPoint.CustomProperties;
            if (!string.IsNullOrEmpty(customProperties))
            {
                typeInfo.TryGetProperty("CustomProperties", out PropertySerializationInfo customProp);
                SerializePropertyCore(customProperties, dataPoint, customProp, "CustomProperties", writer);
            }
        }

        // If position of the writer did not change - nothing was written
        if (writer.Seek(0, SeekOrigin.Current) == elementStartPosition)
        {
            // Remove object ID from the stream
            writer.Seek(-2, SeekOrigin.Current);
            writer.Write((short)0);
            writer.Seek(-2, SeekOrigin.Current);
        }
        else
        {
            // Write the end objectTag
            writer.Write((short)0);
        }
    }

    /// <summary>
    /// Serialize specified object into the binary writer.
    /// Method is called recursively to serialize child objects.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="elementName">Object element name.</param>
    /// <param name="writer">Binary writer.</param>
    internal virtual void SerializeCollection(object objectToSerialize, string elementName, BinaryWriter writer)
    {
        if (objectToSerialize is ICollection collection)
        {
            if (collection.Count == 0)
            {
                return;
            }

            // Write object ID (hash of the name) into the writer
            writer.Write(GetStringHashCode(elementName));

            // Remember position where object data is started
            long elementStartPosition = writer.Seek(0, SeekOrigin.Current);

            if (collection is DataPointCollection dataPoints)
            {
                string dpTypeName = s_dataPointTypeInfo.TypeName;
                bool serX = IsSerializableContent("XValue", dpTypeName);
                bool serY = IsSerializableContent("YValues", dpTypeName);
                bool serIsEmpty = IsSerializableContent("IsEmpty", dpTypeName);
                bool serCustom = IsSerializableContent("CustomProperties", dpTypeName);

                int count = dataPoints.Count;
                for (int i = 0; i < count; i++)
                {
                    DataPoint dp = dataPoints[i];
                    if (dp.GetType() == typeof(DataPoint))
                    {
                        SerializeExactDataPoint(dp, serX, serY, serIsEmpty, serCustom, writer);
                    }
                    else
                    {
                        SerializeDataPoint(dp, GetObjectName(dp), writer);
                    }
                }
            }
            else if (collection is IList list)
            {
                int count = list.Count;
                for (int i = 0; i < count; i++)
                {
                    object obj = list[i];
                    if (obj is DataPoint)
                    {
                        SerializeDataPoint(obj, GetObjectName(obj), writer);
                        continue;
                    }

                    SerializeObject(obj, objectToSerialize, GetObjectName(obj), writer);
                }
            }
            else
            {
                // Enumerate through all objects in collection and serialize them
                foreach (object obj in collection)
                {
                    if (obj is DataPoint)
                    {
                        SerializeDataPoint(obj, GetObjectName(obj), writer);
                        continue;
                    }

                    SerializeObject(obj, objectToSerialize, GetObjectName(obj), writer);
                }
            }

            // If position of the writer did not change - nothing was written
            if (writer.Seek(0, SeekOrigin.Current) == elementStartPosition)
            {
                // Remove object ID from the stream
                writer.Seek(-2, SeekOrigin.Current);
                writer.Write((short)0);
                writer.Seek(-2, SeekOrigin.Current);
            }
            else
            {
                // Write the end objectTag
                writer.Write((short)0);
            }
        }
    }

    /// <summary>
    /// Serialize specified object into the binary writer.
    /// Method is called recursively to serialize child objects.
    /// </summary>
    /// <param name="objectToSerialize">Object to be serialized.</param>
    /// <param name="parent">Parent of the serialized object.</param>
    /// <param name="elementName">Object element name.</param>
    /// <param name="writer">Binary writer.</param>
    internal virtual void SerializeProperty(object objectToSerialize, object parent, string elementName, BinaryWriter writer)
    {
        // Check input parameters
        if (objectToSerialize is null || parent is null)
        {
            return;
        }

        SerializerMetadataCache.GetTypeInfo(parent.GetType()).TryGetProperty(elementName, out PropertySerializationInfo propInfo);
        SerializePropertyCore(objectToSerialize, parent, propInfo, elementName, writer);
    }

    private static void SerializePropertyCore(object objectToSerialize, object parent, PropertySerializationInfo propInfo, BinaryWriter writer)
    {
        SerializePropertyCore(objectToSerialize, parent, propInfo, propInfo.Name, writer);
    }

    private static void SerializePropertyCore(object objectToSerialize, object parent, PropertySerializationInfo propInfo, string elementName, BinaryWriter writer)
    {
        // Check input parameters
        if (objectToSerialize is null || parent is null)
        {
            return;
        }

        // Check if property has non-default value
        if (propInfo is not null)
        {
            if (propInfo.HasDefaultValue)
            {
                if (objectToSerialize.Equals(propInfo.DefaultValue))
                {
                    // Do not serialize properties with default values
                    return;
                }
            }
            else if (!propInfo.ShouldSerialize(parent))
            {
                // Do not serialize properties with default values
                return;
            }

            // Check XmlFormatSerializerStyle attribute
            if (propInfo.IsHidden)
            {
                return;
            }

            // Write property using cached hash
            WritePropertyValue(objectToSerialize, propInfo.NameHash, writer);
            return;
        }

        // Write property
        WritePropertyValue(objectToSerialize, elementName, writer);
    }

    /// <summary>
    /// Writes property value using its name hash.
    /// </summary>
    /// <param name="obj">Object to convert.</param>
    /// <param name="elementName">Object name.</param>
    /// <param name="writer">Binary writer.</param>
    internal static void WritePropertyValue(object obj, string elementName, BinaryWriter writer)
    {
        WritePropertyValue(obj, GetStringHashCode(elementName), writer);
    }

    private static void WritePropertyValue(object obj, short propertyHash, BinaryWriter writer)
    {
        // Write property ID (hash of the name) into the writer
        writer.Write(propertyHash);

        if (obj is bool boolean)
        {
            writer.Write(boolean);
        }
        else if (obj is double @double)
        {
            writer.Write(@double);
        }
        else if (obj is string @string)
        {
            writer.Write(@string);
        }
        else if (obj is int @int)
        {
            writer.Write(@int);
        }
        else if (obj is long @long)
        {
            writer.Write(@long);
        }
        else if (obj is float single)
        {
            writer.Write(single);
        }
        else if (obj.GetType().IsEnum)
        {
            // NOTE: Using 'ToString' method instead of the 'Enum.GetName' fixes
            // an issue (#4314 & #4424) with flagged enumerations when there are
            // more then 1 values set.
            string enumValue = obj.ToString();
            writer.Write(enumValue);
        }
        else if (obj is byte @byte)
        {
            // Write as long
            writer.Write(@byte);
        }
        else if (obj is Font font)
        {
            // Write as string
            writer.Write(FontToString(font));
        }
        else if (obj is Color color1)
        {
            // Write as int
            writer.Write(color1.ToArgb());
        }
        else if (obj is DateTime time)
        {
            // Write as long
            writer.Write(time.Ticks);
        }
        else if (obj is Size size)
        {
            // Write as two integers
            writer.Write(size.Width);
            writer.Write(size.Height);
        }
        else if (obj is double[] arr)
        {

            // Write the size of the array (int)
            writer.Write(arr.Length);

            // Write each element of the array
            foreach (double d in arr)
            {
                writer.Write(d);
            }
        }
        else if (obj is Color[] arr1)
        {

            // Write the size of the array (int)
            writer.Write(arr1.Length);

            // Write each element of the array
            foreach (Color color in arr1)
            {
                writer.Write(color.ToArgb());
            }
        }
        else if (obj is Image image)
        {
            // Save image into the memory stream
            MemoryStream imageStream = new MemoryStream();
            image.Save(imageStream, image.RawFormat);

            // Write the size of the data
            int imageSize = (int)imageStream.Seek(0, SeekOrigin.End);
            imageStream.Seek(0, SeekOrigin.Begin);
            writer.Write(imageSize);

            // Write the data
            writer.Write(imageStream.ToArray());

            imageStream.Close();
        }
        else if (obj is Margins margins)
        {
            // Write as 4 integers
            writer.Write(margins.Top);
            writer.Write(margins.Bottom);
            writer.Write(margins.Left);
            writer.Write(margins.Right);
        }
        else
        {
            throw new InvalidOperationException(SR.ExceptionChartSerializerBinaryTypeUnsupported(obj.GetType().ToString()));
        }
    }

    /// <summary>
    /// Checks if all properties will have a unique ID.
    /// Property ID is a hash of it's name.
    /// !!!USED IN DEBUG BUILD ONLY!!!
    /// </summary>
    /// <param name="propNames">Array of properties names.</param>
    internal static void CheckPropertiesID(List<string> propNames)
    {
#if DEBUG
        if (propNames is null)
            return;

        // Loop through all properties and check the hash values
        foreach (string name1 in propNames)
        {
            foreach (string name2 in propNames)
            {
                if (name1 != name2)
                {
                    if (GetStringHashCode(name1) == GetStringHashCode(name2))
                    {
                        throw new InvalidOperationException(SR.ExceptionChartSerializerBinaryHashCodeDuplicate(name1, name2));
                    }
                }
            }
        }
#endif
    }

    #endregion Serialization methods

    #region Deserialization methods

    /// <summary>
    /// Deserialize specified object from the source using binary format.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="source">Deserialization source.</param>
    internal override void Deserialize(object objectToDeserialize, object source)
    {
        // Check input parameters
        if (objectToDeserialize == null)
        {
            throw new ArgumentNullException(nameof(objectToDeserialize));
        }

        if (source == null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        if (source is string sourceStr)
        {
            Deserialize(objectToDeserialize, sourceStr);
            return;
        }

        if (source is Stream stream)
        {
            Deserialize(objectToDeserialize, stream);
            return;
        }

        if (source is BinaryWriter binaryWriter)
        {
            Deserialize(objectToDeserialize, binaryWriter);
            return;
        }

        throw new ArgumentException(SR.ExceptionChartSerializerSourceObjectInvalid, nameof(source));
    }

    /// <summary>
    /// Deserialize object from the file using binary format.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="fileName">File name to read the data from.</param>
    public void Deserialize(object objectToDeserialize, string fileName)
    {
        using FileStream stream = new FileStream(fileName, FileMode.Open);
        using var binaryReader = new BinaryReader(stream);
        Deserialize(objectToDeserialize, binaryReader);
    }

    /// <summary>
    /// Deserialize object from the stream using binary format.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="stream">Stream to read the data from.</param>
    public void Deserialize(object objectToDeserialize, Stream stream)
    {
        using var binaryReader = new BinaryReader(stream);
        Deserialize(objectToDeserialize, binaryReader);
    }

    /// <summary>
    /// Deserialize object from different types of readers using binary format.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="reader">Binary reader.</param>
    public void Deserialize(object objectToDeserialize, BinaryReader reader)
    {
        // Check input parameters
        if (objectToDeserialize == null)
        {
            throw new ArgumentNullException(nameof(objectToDeserialize));
        }

        if (reader == null)
        {
            throw new ArgumentNullException(nameof(reader));
        }

        // Binary deserializer do not support IsUnknownAttributeIgnored property
        if (IsUnknownAttributeIgnored)
        {
            throw new InvalidOperationException(SR.ExceptionChartSerializerBinaryIgnoreUnknownAttributesUnsupported);
        }

        // Read 15 characters of file header
        char[] header = reader.ReadChars(15);
        if (header[0] != 'D' || header[1] != 'C' || header[2] != 'B' || header[3] != 'F')
        {
            throw new InvalidOperationException(SR.ExceptionChartSerializerBinaryFromatInvalid);
        }

        // Get ID of the root object
        ReadHashID(reader);

        // Reset properties of the root object
        if (IsResetWhenLoading)
        {
            ResetObjectProperties(objectToDeserialize);
        }

        // Deserialize object
        DeserializeObject(objectToDeserialize, null, GetObjectName(objectToDeserialize), reader, false);
    }

    /// <summary>
    /// Deserialize object from the binary format.
    /// Method is called recursively to deserialize child objects.
    /// </summary>
    /// <param name="objectToDeserialize">Object to be deserialized.</param>
    /// <param name="parent">Parent of the deserialized object.</param>
    /// <param name="elementName">Object element name.</param>
    /// <param name="reader">Binary reader object.</param>
    /// <param name="skipElement">if set to <c>true</c> the element will not be set.</param>
    /// <returns>Number of properties set.</returns>
    protected virtual int DeserializeObject(object objectToDeserialize, object parent, string elementName, BinaryReader reader, bool skipElement)
    {
        int setPropertiesNumber = 0;

        // Check input parameters
        if (objectToDeserialize == null)
        {
            return setPropertiesNumber;
        }

        // Special handling for the collections
        TypeSerializationInfo typeInfo = SerializerMetadataCache.GetTypeInfo(objectToDeserialize.GetType());
        int listItemIndex = 0;

        if (objectToDeserialize is IList list)
        {
            // Loop through all list items
            short typeHash;
            while ((typeHash = ReadHashID(reader)) != 0)
            {
                // Get collection item type from hashed type name
                string typeName = typeInfo.ResolveListItemTypeNameByHash(typeHash);

                // Create new item object
                string itemName = null;
                bool reusedObject = false;
                object listItem = GetListNewItem(list, typeName, ref itemName, ref reusedObject);

                // Deserialize list item object
                int itemSetProperties = DeserializeObject(listItem, objectToDeserialize, string.Empty, reader, skipElement);

                // Add item object into the list
                if (!skipElement && (itemSetProperties > 0 || reusedObject))
                {
                    list.Insert(listItemIndex++, listItem);
                }
                // TD: here was removed a code which doesn't work but cause heavy workload: GetListNewItem removes the reusedObject from the list.
                // Add properties set for collection item
                setPropertiesNumber += itemSetProperties;
            }

            return setPropertiesNumber;
        }

        // Get property information by reading the ID
        bool isRoot = parent is null;
        PropertySerializationInfo propInfo;
        while ((propInfo = ReadPropertyInfo(typeInfo, isRoot, reader)) is not null)
        {
            // Read simple properties
            if (propInfo.ShouldSerializeAsAttribute)
            {
                if (SetPropertyValue(objectToDeserialize, typeInfo, propInfo, reader, skipElement))
                {
                    ++setPropertiesNumber;
                }
            }
            else
            {
                if (propInfo.PropertyDescriptor is not null)
                {
                    object innerObject = propInfo.GetValue(objectToDeserialize);

                    // Deserialize inner item object
                    setPropertiesNumber += DeserializeObject(innerObject, objectToDeserialize, propInfo.Name, reader, !IsSerializableContent(propInfo.Name, typeInfo.TypeName));
                }
                else if (!IsUnknownAttributeIgnored)
                {
                    throw new InvalidOperationException(SR.ExceptionChartSerializerPropertyNameUnknown(propInfo.Name, objectToDeserialize.GetType().ToString()));
                }
            }
        }

        return setPropertiesNumber;
    }

    /// <summary>
    /// Reads and sets a property of an object.
    /// </summary>
    /// <param name="obj">Object to set.</param>
    /// <param name="typeInfo">Cached metadata for <paramref name="obj"/>.</param>
    /// <param name="propInfo">Cached property metadata.</param>
    /// <param name="reader">Binary reader.</param>
    /// <param name="skipElement">if set to <see langword="true" /> the property will not be set.</param>
    /// <returns><see langword="true" /> if property was set.</returns>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "<Pending>")]
    private bool SetPropertyValue(object obj, TypeSerializationInfo typeInfo, PropertySerializationInfo propInfo, BinaryReader reader, bool skipElement)
    {
        if (propInfo is not null)
        {
            Type propType = propInfo.PropertyType;
            object objValue;
            if (propType == typeof(bool))
            {
                objValue = reader.ReadBoolean();
            }
            else if (propType == typeof(double))
            {
                objValue = reader.ReadDouble();
            }
            else if (propType == typeof(string))
            {
                objValue = reader.ReadString();
            }
            else if (propType == typeof(int))
            {
                objValue = reader.ReadInt32();
            }
            else if (propType == typeof(long))
            {
                objValue = reader.ReadInt64();
            }
            else if (propType == typeof(float))
            {
                objValue = reader.ReadSingle();
            }
            else if (propType.IsEnum)
            {
                // Read as string
                objValue = Enum.Parse(propType, reader.ReadString());
            }
            else if (propType == typeof(byte))
            {
                objValue = reader.ReadByte();
            }
            else if (propType == typeof(Font))
            {
                // Read as string
                objValue = FontFromString(reader.ReadString());
            }
            else if (propType == typeof(Color))
            {
                // Read as int
                objValue = Color.FromArgb(reader.ReadInt32());
            }
            else if (propType == typeof(DateTime))
            {
                // Read as long
                objValue = new DateTime(reader.ReadInt64());
            }
            else if (propType == typeof(Size))
            {
                // Read as two integers
                objValue = new Size(reader.ReadInt32(), reader.ReadInt32());
            }
            else if (propType == typeof(Margins))
            {
                // Read as 4 integers
                objValue = new Margins(
                    reader.ReadInt32(),
                    reader.ReadInt32(),
                    reader.ReadInt32(),
                    reader.ReadInt32());
            }
            else if (propType == typeof(double[]))
            {
                // Allocate array
                double[] array = new double[reader.ReadInt32()];

                // Read each element of the array
                for (int arrayIndex = 0; arrayIndex < array.Length; arrayIndex++)
                {
                    array[arrayIndex] = reader.ReadDouble();
                }

                objValue = array;
            }
            else if (propType == typeof(Color[]))
            {
                // Allocate array
                Color[] array = new Color[reader.ReadInt32()];

                // Read each element of the array
                for (int arrayIndex = 0; arrayIndex < array.Length; arrayIndex++)
                {
                    array[arrayIndex] = Color.FromArgb(reader.ReadInt32());
                }

                objValue = array;
            }
            else if (propType == typeof(Image))
            {
                // Get image data size
                int imageSize = reader.ReadInt32();

                // Create image stream
                MemoryStream imageStream = new MemoryStream(imageSize + 10);

                // Copy image data into separate stream
                imageStream.Write(reader.ReadBytes(imageSize), 0, imageSize);

                // Create image object
                objValue = new Bitmap(Image.FromStream(imageStream));    // !!! .Net bug when image source stream is closed - can create brush using the image

                // Close image stream
                imageStream.Close();
            }
            else
            {
                throw new InvalidOperationException(SR.ExceptionChartSerializerBinaryTypeUnsupported(obj.GetType().ToString()));
            }

            // Check if this property is serializable content
            if (!skipElement && IsSerializableContent(propInfo.Name, typeInfo.TypeName))
            {
                // Set object value
                propInfo.SetValue(obj, objValue);

                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Reads property ID and returns cached property metadata.
    /// </summary>
    /// <param name="typeInfo">Cached metadata for the target object type.</param>
    /// <param name="isRoot"><see langword="true" /> if deserializing the root object.</param>
    /// <param name="reader">Binary reader.</param>
    /// <returns>Property metadata or <see langword="null" /> when end tag is reached.</returns>
    private static PropertySerializationInfo ReadPropertyInfo(TypeSerializationInfo typeInfo, bool isRoot, BinaryReader reader)
    {
        // Read property ID
        short propertyID = ReadHashID(reader);

        // End objectTag reached
        if (propertyID == 0)
        {
            return null;
        }

        if (typeInfo.TryGetPropertyByHash(propertyID, isRoot, out PropertySerializationInfo propInfo))
        {
            return propInfo;
        }

        // Property was not found
        throw new InvalidOperationException(SR.ExceptionChartSerializerPropertyNotFound);
    }

    #endregion Deserialization methods
}
