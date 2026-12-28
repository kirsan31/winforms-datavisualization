// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Collections;
using System.Collections.Concurrent;
#if NET8_0_OR_GREATER
using System.Collections.Frozen;
#endif
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq.Expressions;
using System.Reflection;
using System.Security;

namespace System.Windows.Forms.DataVisualization.Charting.Utilities;

/// <summary>
/// Identifies a fast-path XML formatting strategy for a property value.
/// </summary>
internal enum FastXmlValueKind : byte
{
    /// <summary>Use the resolved <see cref="TypeConverter" /> or <see cref="object.ToString" />.</summary>
    None = 0,
    /// <summary>Property value is a <see cref="string" />.</summary>
    String = 1,
    /// <summary>Property value is a <see cref="bool" /> without a custom converter.</summary>
    Boolean = 2,
    /// <summary>Property value is an <see cref="int" /> without a custom converter.</summary>
    Int32 = 3,
    /// <summary>Property value is a <see cref="double" /> using standard invariant formatting.</summary>
    Double = 4,
    /// <summary>Property value is a <see cref="float" /> without a custom converter.</summary>
    Single = 5,
    /// <summary>Property value is a <see cref="double" /> array using <see cref="DoubleArrayConverter" />.</summary>
    DoubleArray = 6,
    /// <summary>Property value is a <see cref="Color" />.</summary>
    Color = 7,
    /// <summary>Property value is a <see cref="Color" /> array.</summary>
    ColorArray = 8,
    /// <summary>Property value is a <see cref="Font" />.</summary>
    Font = 9,
    /// <summary>Property value is an <see cref="Image" />.</summary>
    Image = 10,
}

/// <summary>
/// Cached serialization metadata for a single property of a type.
/// </summary>
internal sealed class PropertySerializationInfo
{
    /// <summary>Compiled property getter, or <see langword="null" /> when reflection is required.</summary>
    private readonly Func<object, object> _getter;
    /// <summary>Compiled property setter, or <see langword="null" /> when reflection is required.</summary>
    private readonly Action<object, object> _setter;
    /// <summary>Compiled Boolean <c>ShouldSerialize</c> method, if available.</summary>
    private readonly Func<object, bool> _shouldSerialize;
    /// <summary>Non-Boolean <c>ShouldSerialize</c> method, if available.</summary>
    private readonly MethodInfo _shouldSerializeMethod;
    /// <summary>Compiled <c>Reset</c> method, if available.</summary>
    private readonly Action<object> _reset;

    /// <summary>Gets the reflection metadata for the property.</summary>
    internal PropertyInfo PropertyInfo { get; }
    /// <summary>Gets the property descriptor, if available.</summary>
    internal PropertyDescriptor PropertyDescriptor { get; }
    /// <summary>Gets the property name.</summary>
    internal string Name { get; }
    /// <summary>Gets the binary serialization hash of the property name.</summary>
    internal short NameHash { get; }
    /// <summary>Gets the property type.</summary>
    internal Type PropertyType { get; }
    /// <summary>Gets whether the property can be read.</summary>
    internal bool CanRead { get; }
    /// <summary>Gets whether the property can be written.</summary>
    internal bool CanWrite { get; }
    /// <summary>Gets whether the property has index parameters.</summary>
    internal bool IsIndexer { get; }
    /// <summary>Gets whether the property is named <c>Item</c>.</summary>
    internal bool IsItemName { get; }
    /// <summary>Gets whether the property is named <c>Name</c>.</summary>
    internal bool IsNameProperty { get; }
    /// <summary>Gets whether the readable property type implements an interface named <c>ICollection</c>.</summary>
    internal bool IsCollection { get; }
    /// <summary>Gets whether the readable property type implements an interface named <c>IList</c>.</summary>
    internal bool IsList { get; }
    /// <summary>Gets the serialization visibility specified by the property descriptor, if any.</summary>
    internal SerializationVisibility? Visibility { get; }
    /// <summary>Gets whether the serialization visibility is <see cref="SerializationVisibility.Hidden" />.</summary>
    internal bool IsHidden { get; }
    /// <summary>Gets whether the serialization visibility specifies an attribute for a collection.</summary>
    internal bool SerializeICollAsAttribute { get; }
    /// <summary>Gets whether the property should be serialized as an attribute rather than an element.</summary>
    internal bool ShouldSerializeAsAttribute { get; }
    /// <summary>Gets whether the property is inherited from a base of <see cref="Chart" /> for root serialization.</summary>
    internal bool IsChartBasePropertyForRoot { get; }
    /// <summary>Gets whether the property has a <see cref="DefaultValueAttribute" />.</summary>
    internal bool HasDefaultValue { get; }
    /// <summary>Gets the declared default value, which may be <see langword="null" />.</summary>
    internal object DefaultValue { get; }
    /// <summary>Gets the resolved property converter, if available.</summary>
    internal TypeConverter Converter { get; }
    /// <summary>Gets whether the converter supports conversion to a string.</summary>
    internal bool CanConvertToString { get; }
    /// <summary>Gets whether the converter supports conversion from a string.</summary>
    internal bool CanConvertFromString { get; }
    /// <summary>Gets the fast-path XML formatting kind for this property.</summary>
    internal FastXmlValueKind FastValueKind { get; }

    /// <summary>Initializes the cached metadata for a property.</summary>
    /// <param name="ownerType">Type whose property is being described.</param>
    /// <param name="pi">Reflection metadata for the property.</param>
    /// <param name="pd">Property descriptor, or <see langword="null" /> if unavailable.</param>
    /// <param name="isChartBasePropertyForRoot">Whether the property is inherited from a base of <see cref="Chart" /> for root serialization.</param>
    internal PropertySerializationInfo(
        Type ownerType,
        PropertyInfo pi,
        PropertyDescriptor pd,
        bool isChartBasePropertyForRoot)
    {
        PropertyInfo = pi;
        PropertyDescriptor = pd;
        Name = pi.Name;
        NameHash = SerializerBase.GetStringHashCode(pi.Name);
        PropertyType = pi.PropertyType;
        CanRead = pi.CanRead;
        CanWrite = pi.CanWrite;
        IsIndexer = pi.GetIndexParameters().Length > 0;
        IsItemName = pi.Name == "Item";
        IsNameProperty = pi.Name == "Name";
        IsChartBasePropertyForRoot = isChartBasePropertyForRoot;

        if (pi.CanRead)
        {
            IsCollection = pi.PropertyType.GetInterface("ICollection", true) is not null;
            IsList = pi.PropertyType.GetInterface("IList", true) is not null;
        }

        if (pd is not null)
        {
            SerializationVisibilityAttribute styleAttribute = (SerializationVisibilityAttribute)pd.Attributes[typeof(SerializationVisibilityAttribute)];
            if (styleAttribute is not null)
            {
                Visibility = styleAttribute.Visibility;
                IsHidden = styleAttribute.Visibility == SerializationVisibility.Hidden;
                SerializeICollAsAttribute = styleAttribute.Visibility == SerializationVisibility.Attribute;
            }

            DefaultValueAttribute defValueAttribute = (DefaultValueAttribute)pd.Attributes[typeof(DefaultValueAttribute)];
            if (defValueAttribute is not null)
            {
                HasDefaultValue = true;
                DefaultValue = defValueAttribute.Value;
            }

            Converter = SerializerMetadataCache.ResolveConverter(pd);
            if (Converter is not null)
            {
                CanConvertToString = Converter.CanConvertTo(typeof(string));
                CanConvertFromString = Converter.CanConvertFrom(typeof(string));
            }
        }

        ShouldSerializeAsAttribute = ComputeShouldSerializeAsAttribute(pi, Visibility);
        FastValueKind = ComputeFastValueKind(PropertyType, Converter);

        if (!IsIndexer)
        {
            _getter = CreateGetter(ownerType, pi);
            _setter = CreateSetter(ownerType, pi);

            MethodInfo shouldSerializeMi = ownerType.GetMethod(
                "ShouldSerialize" + pi.Name,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                binder: null,
                Type.EmptyTypes,
                modifiers: null);
            if (shouldSerializeMi is not null)
            {
                if (shouldSerializeMi.ReturnType == typeof(bool))
                {
                    _shouldSerialize = CreateShouldSerializeDelegate(shouldSerializeMi);
                }
                else
                {
                    _shouldSerializeMethod = shouldSerializeMi;
                }
            }

            MethodInfo resetMi = ownerType.GetMethod(
                "Reset" + pi.Name,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                binder: null,
                Type.EmptyTypes,
                modifiers: null);
            if (resetMi is not null)
            {
                _reset = CreateResetDelegate(resetMi);
            }
        }
    }

    /// <summary>Gets the property value from an instance.</summary>
    /// <param name="instance">Instance containing the property.</param>
    /// <returns>The property value.</returns>
    internal object GetValue(object instance)
    {
        if (_getter is not null)
        {
            return _getter(instance);
        }

        return PropertyInfo.GetValue(instance, null);
    }

    /// <summary>Sets the property value on an instance.</summary>
    /// <param name="instance">Instance containing the property.</param>
    /// <param name="value">Value to assign.</param>
    internal void SetValue(object instance, object value)
    {
        if (_setter is not null)
        {
            _setter(instance, value);
            return;
        }

        PropertyInfo.SetValue(instance, value, null);
    }

    /// <summary>Checks the property's <c>ShouldSerialize</c> method, if present.</summary>
    /// <param name="instance">Instance containing the property.</param>
    /// <returns><see langword="false" /> if the method returns Boolean <see langword="false" />; otherwise, <see langword="true" />.</returns>
    internal bool ShouldSerialize(object instance)
    {
        if (_shouldSerialize is not null)
        {
            return _shouldSerialize(instance);
        }

        if (_shouldSerializeMethod is not null)
        {
            object result = _shouldSerializeMethod.Invoke(instance, null);
            return !(result is bool b && !b);
        }

        return true;
    }

    /// <summary>Invokes the property's <c>Reset</c> method, if present.</summary>
    /// <param name="instance">Instance containing the property.</param>
    /// <returns><see langword="true" /> if the method was invoked; otherwise, <see langword="false" />.</returns>
    internal bool TryInvokeReset(object instance)
    {
        if (_reset is not null)
        {
            _reset(instance);
            return true;
        }

        return false;
    }

    /// <summary>Determines whether a property is serialized as an attribute.</summary>
    /// <param name="pi">Reflection metadata for the property.</param>
    /// <param name="visibility">Explicit serialization visibility, if specified.</param>
    /// <returns><see langword="true" /> for an attribute; <see langword="false" /> for an element.</returns>
    private static bool ComputeShouldSerializeAsAttribute(PropertyInfo pi, SerializationVisibility? visibility)
    {
        if (visibility.HasValue)
        {
            if (visibility.Value == SerializationVisibility.Attribute)
            {
                return true;
            }

            if (visibility.Value == SerializationVisibility.Element)
            {
                return false;
            }
        }

        if (!pi.PropertyType.IsClass)
        {
            return true;
        }

        if (pi.PropertyType == typeof(string) ||
            pi.PropertyType == typeof(Font) ||
            pi.PropertyType == typeof(Color) ||
            pi.PropertyType == typeof(Image))
        {
            return true;
        }

        return false;
    }

    /// <summary>Determines the fast-path XML formatting kind for a property type and converter.</summary>
    /// <param name="propertyType">Declared type of the property.</param>
    /// <param name="converter">Resolved converter for the property, or <see langword="null" />.</param>
    /// <returns>The matching <see cref="FastXmlValueKind" />.</returns>
    private static FastXmlValueKind ComputeFastValueKind(Type propertyType, TypeConverter converter)
    {
        if (propertyType == typeof(string))
        {
            return FastXmlValueKind.String;
        }

        if (propertyType == typeof(Font))
        {
            return FastXmlValueKind.Font;
        }

        if (propertyType == typeof(Color))
        {
            return FastXmlValueKind.Color;
        }

        if (propertyType == typeof(Color[]))
        {
            return FastXmlValueKind.ColorArray;
        }

        if (propertyType == typeof(Image))
        {
            return FastXmlValueKind.Image;
        }

        Type converterType = converter?.GetType();
        if (propertyType == typeof(bool) && (converterType is null || converterType == typeof(BooleanConverter)))
        {
            return FastXmlValueKind.Boolean;
        }

        if (propertyType == typeof(int) && (converterType is null || converterType == typeof(Int32Converter)))
        {
            return FastXmlValueKind.Int32;
        }

        if (propertyType == typeof(double) &&
            (converterType is null || converterType == typeof(DoubleConverter) || converterType == typeof(DataPointValueConverter)))
        {
            return FastXmlValueKind.Double;
        }

        if (propertyType == typeof(float) && (converterType is null || converterType == typeof(SingleConverter)))
        {
            return FastXmlValueKind.Single;
        }

        if (propertyType == typeof(double[]) && converterType == typeof(DoubleArrayConverter))
        {
            return FastXmlValueKind.DoubleArray;
        }

        return FastXmlValueKind.None;
    }

    /// <summary>Creates a compiled getter for an instance property.</summary>
    /// <param name="ownerType">Type whose property is being described.</param>
    /// <param name="pi">Reflection metadata for the property.</param>
    /// <returns>The compiled getter, or <see langword="null" /> if it cannot be created.</returns>
    private static Func<object, object> CreateGetter(Type ownerType, PropertyInfo pi)
    {
        if (!pi.CanRead)
        {
            return null;
        }

        MethodInfo getMethod = pi.GetGetMethod(nonPublic: true);
        if (getMethod is null || getMethod.IsStatic)
        {
            return null;
        }

        Type targetType = pi.DeclaringType ?? ownerType;
        ParameterExpression instanceParam = Expression.Parameter(typeof(object), "instance");
        UnaryExpression typedInstance = Expression.Convert(instanceParam, targetType);
        MethodCallExpression call = Expression.Call(typedInstance, getMethod);
        UnaryExpression boxed = Expression.Convert(call, typeof(object));
        return Expression.Lambda<Func<object, object>>(boxed, instanceParam).Compile();
    }

    /// <summary>Creates a compiled setter for an instance property.</summary>
    /// <param name="ownerType">Type whose property is being described.</param>
    /// <param name="pi">Reflection metadata for the property.</param>
    /// <returns>The compiled setter, or <see langword="null" /> if reflection is required.</returns>
    private static Action<object, object> CreateSetter(Type ownerType, PropertyInfo pi)
    {
        if (!pi.CanWrite || ownerType.IsValueType)
        {
            return null;
        }

        MethodInfo setMethod = pi.GetSetMethod(nonPublic: true);
        if (setMethod is null || setMethod.IsStatic)
        {
            return null;
        }

        Type targetType = pi.DeclaringType ?? ownerType;
        if (targetType.IsValueType)
        {
            return null;
        }

        ParameterExpression instanceParam = Expression.Parameter(typeof(object), "instance");
        ParameterExpression valueParam = Expression.Parameter(typeof(object), "value");
        UnaryExpression typedInstance = Expression.Convert(instanceParam, targetType);
        UnaryExpression typedValue = Expression.Convert(valueParam, pi.PropertyType);
        MethodCallExpression call = Expression.Call(typedInstance, setMethod, typedValue);
        return Expression.Lambda<Action<object, object>>(call, instanceParam, valueParam).Compile();
    }

    /// <summary>Creates a compiled delegate for a Boolean <c>ShouldSerialize</c> method.</summary>
    /// <param name="mi">Method to invoke.</param>
    /// <returns>The compiled delegate.</returns>
    private static Func<object, bool> CreateShouldSerializeDelegate(MethodInfo mi)
    {
        ParameterExpression instanceParam = Expression.Parameter(typeof(object), "instance");
        UnaryExpression typedInstance = Expression.Convert(instanceParam, mi.DeclaringType);
        MethodCallExpression call = Expression.Call(typedInstance, mi);
        return Expression.Lambda<Func<object, bool>>(call, instanceParam).Compile();
    }

    /// <summary>Creates a compiled delegate for a <c>Reset</c> method.</summary>
    /// <param name="mi">Method to invoke.</param>
    /// <returns>The compiled delegate.</returns>
    private static Action<object> CreateResetDelegate(MethodInfo mi)
    {
        ParameterExpression instanceParam = Expression.Parameter(typeof(object), "instance");
        UnaryExpression typedInstance = Expression.Convert(instanceParam, mi.DeclaringType);
        MethodCallExpression call = Expression.Call(typedInstance, mi);
        return Expression.Lambda<Action<object>>(call, instanceParam).Compile();
    }
}

/// <summary>
/// Cached serialization metadata for a single <see cref="Type"/>.
/// </summary>
internal sealed class TypeSerializationInfo
{
#if NET8_0_OR_GREATER
    /// <summary>Properties indexed by name, excluding indexers.</summary>
    private readonly FrozenDictionary<string, PropertySerializationInfo> _propertiesByName;
    /// <summary>Deserializable properties indexed by hash for a root object.</summary>
    private readonly FrozenDictionary<short, PropertySerializationInfo> _propertiesByHashForRoot;
    /// <summary>Deserializable properties indexed by hash for a child object.</summary>
    private readonly FrozenDictionary<short, PropertySerializationInfo> _propertiesByHashForChild;
#else
    /// <summary>Properties indexed by name, excluding indexers.</summary>
    private readonly Dictionary<string, PropertySerializationInfo> _propertiesByName;
    /// <summary>Deserializable properties indexed by hash for a root object.</summary>
    private readonly Dictionary<short, PropertySerializationInfo> _propertiesByHashForRoot;
    /// <summary>Deserializable properties indexed by hash for a child object.</summary>
    private readonly Dictionary<short, PropertySerializationInfo> _propertiesByHashForChild;
#endif
    /// <summary>Type returned by the integer indexer of a list, if available.</summary>
    private readonly Type _intIndexerItemType;
    /// <summary>Binary serialization hash of the integer indexer's item type name.</summary>
    private readonly short _intIndexerItemTypeHash;
    /// <summary>Lazy lookup of derived list item type names by hash.</summary>
    private Dictionary<short, string> _derivedListItemTypeNames;

    /// <summary>Gets the type described by this metadata.</summary>
    internal Type Type { get; }
    /// <summary>Gets the type name.</summary>
    internal string TypeName { get; }
    /// <summary>Gets the cached metadata for the type's public properties.</summary>
    internal PropertySerializationInfo[] Properties { get; }
    /// <summary>Gets non-hidden properties serialized as XML attributes in declaration order.</summary>
    internal PropertySerializationInfo[] XmlAttributeProperties { get; }
    /// <summary>Gets non-hidden properties serialized as XML child elements in declaration order.</summary>
    internal PropertySerializationInfo[] XmlChildProperties { get; }
    /// <summary>Gets a factory for the type, or <see langword="null" /> when no suitable constructor is available.</summary>
    internal Func<object> CreateInstance { get; }

    /// <summary>Initializes the cached metadata for a type.</summary>
    /// <param name="type">Type whose serialization metadata is cached.</param>
    internal TypeSerializationInfo(Type type)
    {
        Type = type;
        TypeName = type.Name;

        PropertyInfo[] rawProperties = type.GetProperties();
        PropertyDescriptorCollection descriptors = TypeDescriptor.GetProperties(type);
        bool isChartDerived = typeof(Chart).IsAssignableFrom(type);

        PropertySerializationInfo[] props = new PropertySerializationInfo[rawProperties.Length];
        List<PropertySerializationInfo> xmlAttrProps = new(rawProperties.Length);
        List<PropertySerializationInfo> xmlChildProps = new();
        Dictionary<string, PropertySerializationInfo> byName = new(rawProperties.Length, StringComparer.Ordinal);
        Dictionary<short, PropertySerializationInfo> byHashForChild = new(rawProperties.Length);
        Dictionary<short, PropertySerializationInfo> byHashForRoot = isChartDerived
            ? new Dictionary<short, PropertySerializationInfo>(rawProperties.Length)
            : null;

        for (int i = 0; i < rawProperties.Length; i++)
        {
            PropertyInfo pi = rawProperties[i];
            bool isChartBaseForRoot = isChartDerived && ComputeIsChartBasePropertyForRoot(type, pi);
            PropertyDescriptor pd = descriptors[pi.Name];
            PropertySerializationInfo propInfo = new(type, pi, pd, isChartBaseForRoot);
            props[i] = propInfo;

            if (!propInfo.IsHidden)
            {
                if (propInfo.IsCollection && !propInfo.SerializeICollAsAttribute)
                {
                    xmlChildProps.Add(propInfo);
                }
                else if (propInfo.CanRead && propInfo.CanWrite && !propInfo.IsItemName)
                {
                    if (propInfo.ShouldSerializeAsAttribute)
                    {
                        xmlAttrProps.Add(propInfo);
                    }
                    else
                    {
                        xmlChildProps.Add(propInfo);
                    }
                }
            }

            if (!propInfo.IsIndexer)
            {
                if (!byName.TryGetValue(propInfo.Name, out PropertySerializationInfo existing) ||
                    (existing.PropertyInfo.DeclaringType is not null &&
                     propInfo.PropertyInfo.DeclaringType is not null &&
                     existing.PropertyInfo.DeclaringType.IsAssignableFrom(propInfo.PropertyInfo.DeclaringType)))
                {
                    byName[propInfo.Name] = propInfo;
                }
            }

            if (propInfo.IsCollection || (propInfo.CanRead && propInfo.CanWrite && !propInfo.IsItemName))
            {
                byHashForChild.TryAdd(propInfo.NameHash, propInfo);
                if (byHashForRoot is not null && !isChartBaseForRoot)
                {
                    byHashForRoot.TryAdd(propInfo.NameHash, propInfo);
                }
            }
        }

        Properties = props;
        XmlAttributeProperties = xmlAttrProps.Count > 0 ? xmlAttrProps.ToArray() : [];
        XmlChildProperties = xmlChildProps.Count > 0 ? xmlChildProps.ToArray() : [];

#if NET8_0_OR_GREATER
        _propertiesByName = byName.ToFrozenDictionary(StringComparer.Ordinal);
        _propertiesByHashForChild = byHashForChild.ToFrozenDictionary();
        _propertiesByHashForRoot = byHashForRoot is not null
            ? byHashForRoot.ToFrozenDictionary()
            : _propertiesByHashForChild;
#else
        _propertiesByName = byName;
        _propertiesByHashForChild = byHashForChild;
        _propertiesByHashForRoot = byHashForRoot ?? byHashForChild;
#endif

        if (typeof(IList).IsAssignableFrom(type))
        {
            PropertyInfo intIndexer = type.GetProperty("Item", [typeof(int)]);
            if (intIndexer is not null)
            {
                _intIndexerItemType = intIndexer.PropertyType;
                _intIndexerItemTypeHash = SerializerBase.GetStringHashCode(_intIndexerItemType.Name);
            }
        }

        if (type.IsValueType)
        {
            CreateInstance = Expression.Lambda<Func<object>>(Expression.Convert(Expression.New(type), typeof(object))).Compile();
        }
        else if (!type.IsAbstract)
        {
            ConstructorInfo defaultCtor = type.GetConstructor(Type.EmptyTypes);
            if (defaultCtor is not null)
            {
                CreateInstance = Expression.Lambda<Func<object>>(Expression.New(defaultCtor)).Compile();
            }
        }
    }

    /// <summary>Looks up a non-indexer property by name.</summary>
    /// <param name="name">Property name.</param>
    /// <param name="prop">Cached property metadata when found; otherwise, <see langword="null" />.</param>
    /// <returns><see langword="true" /> if the property was found; otherwise, <see langword="false" />.</returns>
    internal bool TryGetProperty(string name, out PropertySerializationInfo prop)
    {
        if (name is null)
        {
            prop = null;
            return false;
        }

        return _propertiesByName.TryGetValue(name, out prop);
    }

    /// <summary>Looks up a deserializable property by its binary hash.</summary>
    /// <param name="hash">Property name hash.</param>
    /// <param name="isRoot">Whether the property belongs to the root object.</param>
    /// <param name="prop">Cached property metadata when found; otherwise, <see langword="null" />.</param>
    /// <returns><see langword="true" /> if the property was found; otherwise, <see langword="false" />.</returns>
    internal bool TryGetPropertyByHash(short hash, bool isRoot, out PropertySerializationInfo prop)
    {
        return isRoot
            ? _propertiesByHashForRoot.TryGetValue(hash, out prop)
            : _propertiesByHashForChild.TryGetValue(hash, out prop);
    }

    /// <summary>Resolves a list item type name from its binary hash.</summary>
    /// <param name="typeHash">Item type name hash.</param>
    /// <returns>The matching type name, or an empty string if no match is found.</returns>
    internal string ResolveListItemTypeNameByHash(short typeHash)
    {
        if (_intIndexerItemType is null)
        {
            return string.Empty;
        }

        if (_intIndexerItemTypeHash == typeHash)
        {
            return _intIndexerItemType.Name;
        }

        Dictionary<short, string> derived = _derivedListItemTypeNames;
        if (derived is null)
        {
            derived = BuildDerivedListItemTypeNames(_intIndexerItemType);
            _derivedListItemTypeNames = derived;
        }

        return derived.TryGetValue(typeHash, out string name) ? name : string.Empty;
    }

    /// <summary>Builds a hash lookup for exported subclasses of a list item type.</summary>
    /// <param name="baseItemType">Base item type whose assembly is searched.</param>
    /// <returns>Derived type names indexed by their binary hashes.</returns>
    private static Dictionary<short, string> BuildDerivedListItemTypeNames(Type baseItemType)
    {
        Dictionary<short, string> result = new();
        Assembly assembly = baseItemType.Assembly;
        if (assembly is not null)
        {
            Type[] assemblyTypes = assembly.GetExportedTypes();
            foreach (Type candidate in assemblyTypes)
            {
                if (candidate.IsSubclassOf(baseItemType))
                {
                    result.TryAdd(SerializerBase.GetStringHashCode(candidate.Name), candidate.Name);
                }
            }
        }

        return result;
    }

    /// <summary>Determines whether a property is inherited from a base of <see cref="Chart" />.</summary>
    /// <param name="objectType">Type whose property is being checked.</param>
    /// <param name="pi">Reflection metadata for the property.</param>
    /// <returns><see langword="true" /> if the property is inherited from a base of <see cref="Chart" />; otherwise, <see langword="false" />.</returns>
    private static bool ComputeIsChartBasePropertyForRoot(Type objectType, PropertyInfo pi)
    {
        Type currentType = objectType;
        while (currentType is not null)
        {
            if (pi.DeclaringType == currentType)
            {
                return false;
            }

            if (currentType == typeof(Chart))
            {
                return true;
            }

            currentType = currentType.BaseType;
        }

        return false;
    }
}

/// <summary>
/// Cached lookup and factory metadata for deserializing items into an <see cref="IList"/>.
/// </summary>
internal sealed class ListItemAccessor
{
    /// <summary>Gets the string indexer matching the item type, if available.</summary>
    internal PropertyInfo StringIndexer { get; }
    /// <summary>Gets a compiled delegate for <c>IndexOf(string)</c>, if available.</summary>
    internal Func<IList, string, int> StringIndexOf { get; }
    /// <summary>Gets a factory for the target item type, if available.</summary>
    internal Func<object> Factory { get; }
    /// <summary>Gets the specified item type or the string indexer's return type, if available.</summary>
    internal Type TargetItemType { get; }

    /// <summary>Initializes the lookup and factory metadata for a list item.</summary>
    /// <param name="listType">Type of the list.</param>
    /// <param name="itemType">Requested item type, or <see langword="null" /> to infer it from the string indexer.</param>
    internal ListItemAccessor(Type listType, Type itemType)
    {
        StringIndexer = listType.GetProperty("Item", itemType, [typeof(string)]);
        MethodInfo indexOfMi = listType.GetMethod("IndexOf", [typeof(string)]);
        if (indexOfMi is not null && indexOfMi.ReturnType == typeof(int))
        {
            ParameterExpression listParam = Expression.Parameter(typeof(IList), "list");
            ParameterExpression nameParam = Expression.Parameter(typeof(string), "name");
            UnaryExpression typedList = Expression.Convert(listParam, indexOfMi.DeclaringType);
            MethodCallExpression call = Expression.Call(typedList, indexOfMi, nameParam);
            StringIndexOf = Expression.Lambda<Func<IList, string, int>>(call, listParam, nameParam).Compile();
        }

        TargetItemType = itemType ?? StringIndexer?.PropertyType;
        if (TargetItemType is not null)
        {
            Factory = SerializerMetadataCache.GetTypeInfo(TargetItemType).CreateInstance;
        }
    }
}

/// <summary>
/// Process-wide cache of reflection and <see cref="TypeDescriptor"/> metadata used by chart serializers.
/// </summary>
internal static class SerializerMetadataCache
{
    /// <summary>Cached serialization metadata indexed by type.</summary>
    private static readonly ConcurrentDictionary<Type, TypeSerializationInfo> _typeCache = new();
    /// <summary>Cached chart types indexed by case-insensitive name.</summary>
    private static readonly ConcurrentDictionary<string, Type> _chartTypeByNameCache = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Cached chart converters indexed by converter type name.</summary>
    private static readonly ConcurrentDictionary<string, TypeConverter> _converterByTypeNameCache = new(StringComparer.Ordinal);
    /// <summary>Cached accessors indexed by list and item types.</summary>
    private static readonly ConcurrentDictionary<(Type ListType, Type ItemType), ListItemAccessor> _listItemAccessorCache = new();
    /// <summary>Namespace prefix used to resolve chart types by name.</summary>
    private static readonly string _chartNamespacePrefix = typeof(Chart).Namespace + ".";
    /// <summary>Cached names of <see cref="CommonCustomProperties" /> indexed by enum value.</summary>
    internal static readonly string[] CommonCustomPropertyNames = BuildCommonCustomPropertyNames();
    /// <summary>Cached <see cref="DataPoint" /> property metadata indexed by <see cref="CommonCustomProperties" /> value.</summary>
    internal static readonly PropertySerializationInfo[] DataPointCommonCustomProperties = BuildDataPointCommonCustomProperties();

    /// <summary>Gets or creates serialization metadata for a type.</summary>
    /// <param name="type">Type whose metadata is requested.</param>
    /// <returns>The cached type metadata.</returns>
    internal static TypeSerializationInfo GetTypeInfo(Type type)
    {
        return _typeCache.GetOrAdd(type, static t => new TypeSerializationInfo(t));
    }

    /// <summary>Resolves a chart namespace type by its case-insensitive name.</summary>
    /// <param name="itemTypeName">Type name.</param>
    /// <returns>The resolved type, or <see langword="null" /> if it cannot be resolved.</returns>
    internal static Type ResolveChartTypeByName(string itemTypeName)
    {
        if (string.IsNullOrEmpty(itemTypeName))
        {
            return null;
        }

        return _chartTypeByNameCache.GetOrAdd(
            itemTypeName,
            static name => Type.GetType(_chartNamespacePrefix + name, throwOnError: false, ignoreCase: true));
    }

    /// <summary>Gets or creates an accessor for a list and item type.</summary>
    /// <param name="listType">Type of the list.</param>
    /// <param name="itemType">Requested item type, or <see langword="null" /> to infer it from the string indexer.</param>
    /// <returns>The cached list item accessor.</returns>
    internal static ListItemAccessor GetListItemAccessor(Type listType, Type itemType)
    {
        return _listItemAccessorCache.GetOrAdd(
            (listType, itemType),
            static key => new ListItemAccessor(key.ListType, key.ItemType));
    }

    /// <summary>Resolves a converter from a property descriptor or its property type.</summary>
    /// <param name="pd">Descriptor of the property.</param>
    /// <returns>The resolved converter.</returns>
    internal static TypeConverter ResolveConverter(PropertyDescriptor pd)
    {
        TypeConverterAttribute typeConverterAttrib = (TypeConverterAttribute)pd.Attributes[typeof(TypeConverterAttribute)];
        if (typeConverterAttrib is not null && typeConverterAttrib.ConverterTypeName.Length > 0)
        {
            TypeConverter result = FindConverterByTypeName(typeConverterAttrib.ConverterTypeName);
            if (result is not null)
            {
                return result;
            }

            try
            {
                return pd.Converter;
            }
            catch (SecurityException)
            {
            }
            catch (MethodAccessException)
            {
            }
        }

        return TypeDescriptor.GetConverter(pd.PropertyType);
    }

    /// <summary>Finds or creates a known chart converter by type name.</summary>
    /// <param name="converterTypeName">Converter type name, optionally assembly-qualified.</param>
    /// <returns>The cached converter, or <see langword="null" /> if the type is not recognized.</returns>
    internal static TypeConverter FindConverterByTypeName(string converterTypeName)
    {
        if (_converterByTypeNameCache.TryGetValue(converterTypeName, out TypeConverter cached))
        {
            return cached;
        }

        ReadOnlySpan<char> typeStr = converterTypeName.AsSpan();
        int ind = typeStr.IndexOf(',');
        if (ind > -1)
        {
            typeStr = typeStr[..ind];
        }

        TypeConverter result = null;
        if (typeStr.EndsWith(".CustomPropertiesTypeConverter", StringComparison.OrdinalIgnoreCase)) { result = new CustomPropertiesTypeConverter(); }
        else if (typeStr.EndsWith(".DoubleNanValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new DoubleNanValueConverter(); }
        else if (typeStr.EndsWith(".DoubleDateNanValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new DoubleDateNanValueConverter(); }
        else if (typeStr.EndsWith(".ElementPositionConverter", StringComparison.OrdinalIgnoreCase)) { result = new ElementPositionConverter(); }
        else if (typeStr.EndsWith(".SeriesAreaNameConverter", StringComparison.OrdinalIgnoreCase)) { result = new SeriesAreaNameConverter(); }
        else if (typeStr.EndsWith(".ChartDataSourceConverter", StringComparison.OrdinalIgnoreCase)) { result = new ChartDataSourceConverter(); }
        else if (typeStr.EndsWith(".SeriesDataSourceMemberConverter", StringComparison.OrdinalIgnoreCase)) { result = new SeriesDataSourceMemberConverter(); }
        else if (typeStr.EndsWith(".SeriesLegendNameConverter", StringComparison.OrdinalIgnoreCase)) { result = new SeriesLegendNameConverter(); }
        else if (typeStr.EndsWith(".ChartTypeConverter", StringComparison.OrdinalIgnoreCase)) { result = new ChartTypeConverter(); }
        else if (typeStr.EndsWith(".SeriesNameConverter", StringComparison.OrdinalIgnoreCase)) { result = new SeriesNameConverter(); }
        else if (typeStr.EndsWith(".NoNameExpandableObjectConverter", StringComparison.OrdinalIgnoreCase)) { result = new NoNameExpandableObjectConverter(); }
        else if (typeStr.EndsWith(".DoubleArrayConverter", StringComparison.OrdinalIgnoreCase)) { result = new DoubleArrayConverter(); }
        else if (typeStr.EndsWith(".DataPointValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new DataPointValueConverter(); }
        else if (typeStr.EndsWith(".SeriesYValueTypeConverter", StringComparison.OrdinalIgnoreCase)) { result = new SeriesYValueTypeConverter(typeof(ChartValueType)); }
        else if (typeStr.EndsWith(".ColorArrayConverter", StringComparison.OrdinalIgnoreCase)) { result = new ColorArrayConverter(); }
        else if (typeStr.EndsWith(".LegendAreaNameConverter", StringComparison.OrdinalIgnoreCase)) { result = new LegendAreaNameConverter(); }
        else if (typeStr.EndsWith(".LegendConverter", StringComparison.OrdinalIgnoreCase)) { result = new LegendConverter(); }
        else if (typeStr.EndsWith(".SizeEmptyValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new SizeEmptyValueConverter(); }
        else if (typeStr.EndsWith(".MarginExpandableObjectConverter", StringComparison.OrdinalIgnoreCase)) { result = new MarginExpandableObjectConverter(); }
        else if (typeStr.EndsWith(".IntNanValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new IntNanValueConverter(); }
        else if (typeStr.EndsWith(".AxesArrayConverter", StringComparison.OrdinalIgnoreCase)) { result = new AxesArrayConverter(); }
        else if (typeStr.EndsWith(".AxisLabelDateValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new AxisLabelDateValueConverter(); }
        else if (typeStr.EndsWith(".AxisMinMaxValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new AxisMinMaxValueConverter(); }
        else if (typeStr.EndsWith(".AxisCrossingValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new AxisCrossingValueConverter(); }
        else if (typeStr.EndsWith(".AxisMinMaxAutoValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new AxisMinMaxAutoValueConverter(); }
        else if (typeStr.EndsWith(".StripLineTitleAngleConverter", StringComparison.OrdinalIgnoreCase)) { result = new StripLineTitleAngleConverter(); }
        else if (typeStr.EndsWith(".AxisIntervalValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new AxisIntervalValueConverter(); }
        else if (typeStr.EndsWith(".AxisElementIntervalValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new AxisElementIntervalValueConverter(); }
        else if (typeStr.EndsWith(".AnchorPointValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new AnchorPointValueConverter(); }
        else if (typeStr.EndsWith(".AnnotationAxisValueConverter", StringComparison.OrdinalIgnoreCase)) { result = new AnnotationAxisValueConverter(); }

        if (result is not null)
        {
            return _converterByTypeNameCache.GetOrAdd(converterTypeName, result);
        }

        return null;
    }

    /// <summary>Builds a lookup table of <see cref="CommonCustomProperties" /> names indexed by enum value.</summary>
    /// <returns>The indexed array of property names.</returns>
    private static string[] BuildCommonCustomPropertyNames()
    {
        CommonCustomProperties[] values = Enum.GetValues<CommonCustomProperties>();
        int max = 0;
        for (int i = 0; i < values.Length; i++)
        {
            int val = (int)values[i];
            if (val > max)
            {
                max = val;
            }
        }

        string[] names = new string[max + 1];
        for (int i = 0; i < values.Length; i++)
        {
            names[(int)values[i]] = values[i].ToString();
        }

        return names;
    }

    /// <summary>Builds a lookup table of <see cref="DataPoint" /> property metadata indexed by <see cref="CommonCustomProperties" /> value.</summary>
    /// <returns>The indexed array of property metadata.</returns>
    private static PropertySerializationInfo[] BuildDataPointCommonCustomProperties()
    {
        TypeSerializationInfo dpInfo = GetTypeInfo(typeof(DataPoint));
        string[] names = CommonCustomPropertyNames;
        PropertySerializationInfo[] props = new PropertySerializationInfo[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            if (names[i] is not null && dpInfo.TryGetProperty(names[i], out PropertySerializationInfo prop))
            {
                props[i] = prop;
            }
        }

        return props;
    }
}
