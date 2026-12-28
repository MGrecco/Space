// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FirstLight.Core;

/// <summary>Reads the JSON files creators write, and puts what is wrong with one in
/// plain words.</summary>
internal static class ContentFile
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static T Read<T>(string text, string fileName) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, Json) ?? throw new JsonException("the file is empty");
        }
        catch (JsonException e)
        {
            var place = e.LineNumber is { } line ? $", line {line + 1}" : "";
            throw new ContentException(fileName + place, [Plain(e)]);
        }
    }

    private static string Plain(JsonException e)
    {
        var at = e.Path is { Length: > 2 } path ? $"{path[2..]}: " : "";
        if (Regex.Match(e.Message, "^The JSON property '(.+?)' could not be mapped") is { Success: true } unknown)
            return $"{at}there is no setting called \"{unknown.Groups[1].Value}\" here; check the spelling";
        if (Regex.Match(e.Message, "missing required properties including: (.+?)\\.( |$)") is { Success: true } missing)
            return $"{at}these are missing: {missing.Groups[1].Value.Replace('\'', '"')}";
        if (e.Message.StartsWith("The JSON value could not be converted", StringComparison.Ordinal)) return $"{at}this value is not of the right kind, or not one of the words allowed here";
        return e.Message;
    }
}
