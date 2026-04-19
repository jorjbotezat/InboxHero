using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

using InboxHero.Shared.Kernel.SeedWork;

namespace InboxHero.Shared.Kernel.Serialization;

public sealed class ValueObjectJsonConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert)
        => typeToConvert is not null
           && !typeToConvert.IsAbstract
           && typeof(ValueObject).IsAssignableFrom(typeToConvert)
           && typeToConvert.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                .Any(c => c.GetParameters().Length == 1);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        var ctor = typeToConvert.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .First(c => c.GetParameters().Length == 1);
        var paramType = ctor.GetParameters()[0].ParameterType;
        var valueProp = typeToConvert.GetProperty("Value", BindingFlags.Public | BindingFlags.Instance);

        var converterType = typeof(ValueObjectConverter<>).MakeGenericType(typeToConvert);
        return (JsonConverter)Activator.CreateInstance(converterType, ctor, paramType, valueProp)!;
    }

    private sealed class ValueObjectConverter<T>(ConstructorInfo constructorInfo, Type paramType, PropertyInfo? valueProperty) : JsonConverter<T> where T : ValueObject
    {
        public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var param = JsonSerializer.Deserialize(ref reader, paramType, options);
            if (param is null)
            {
                if (reader.TokenType == JsonTokenType.Null)
                {
                    return null;
                }

                throw new JsonException(
                    $"Cannot deserialize {paramType.Name} for {typeToConvert.Name}.");
            }
            return (T)constructorInfo.Invoke([param]);
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            if (value is null) { writer.WriteNullValue(); return; }
            if (valueProperty is not null)
            {
                var propVal = valueProperty.GetValue(value);
                JsonSerializer.Serialize(writer, propVal, valueProperty.PropertyType, options);
            }
            else
            {
                writer.WriteStringValue(value.ToString());
            }
        }
    }
}
