using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using TorettoLauncher.Models;

namespace TorettoLauncher.ViewModels;

/// <summary>
/// Traduce los metadatos de Modrinth a textos legibles en español y convierte
/// el cuerpo Markdown/HTML de un proyecto en una descripción sin formato.
/// </summary>
public static class ContentDisplayFormatter
{
    private static readonly Dictionary<string, string> CategoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["optimization"] = "Optimización",
        ["utility"] = "Utilidad",
        ["library"] = "Librería",
        ["adventure"] = "Aventura",
        ["decoration"] = "Decoración",
        ["worldgen"] = "Generación de mundos",
        ["game-mechanics"] = "Mecánicas",
        ["equipment"] = "Equipamiento",
        ["magic"] = "Magia",
        ["technology"] = "Tecnología",
        ["storage"] = "Almacenamiento",
        ["transportation"] = "Transporte",
        ["mobs"] = "Criaturas",
        ["food"] = "Comida",
        ["management"] = "Gestión",
        ["mining"] = "Minería",
        ["building"] = "Construcción",
        ["combat"] = "Combate",
        ["challenging"] = "Desafío",
        ["multiplayer"] = "Multijugador",
        ["lightweight"] = "Ligero",
        ["realistic"] = "Realista",
        ["vanilla-like"] = "Estilo vanilla",
        ["cartoon"] = "Caricatura",
        ["fantasy"] = "Fantasía",
        ["medieval"] = "Medieval",
        ["modern"] = "Moderno",
        ["themed"] = "Temático",
        ["locale"] = "Idioma",
        ["modded"] = "Con mods",
        ["entities"] = "Entidades",
        ["models"] = "Modelos",
        ["tweaks"] = "Ajustes",
        ["blocks"] = "Bloques",
        ["items"] = "Ítems",
        ["colored-lighting"] = "Iluminación de color",
        ["bloom"] = "Brillo",
        ["shadows"] = "Sombras",
        ["reflections"] = "Reflejos",
        ["atmosphere"] = "Atmósfera",
        ["pbr"] = "PBR",
        ["foliage"] = "Follaje",
        ["potato"] = "Calidad mínima",
        ["high"] = "Calidad alta",
        ["medium"] = "Calidad media",
        ["low"] = "Calidad baja",
    };

    private static readonly Dictionary<string, string> LoaderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fabric"] = "Fabric",
        ["quilt"] = "Quilt",
        ["forge"] = "Forge",
        ["neoforge"] = "NeoForge",
        ["neoforged"] = "NeoForge",
        ["iris"] = "Iris",
        ["optifine"] = "OptiFine",
        ["minecraft"] = "Minecraft",
        ["datapack"] = "Datapack",
    };

    private static readonly Regex CompiledImageLink = new(
        @"\[!\[[^\]]*\]\([^)]+\)\]\([^)]+\)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex CompiledImage = new(
        @"!\[[^\]]*\]\([^)]+\)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex CompiledLink = new(
        @"\[([^\]]+)\]\([^)]+\)",
        RegexOptions.Compiled);

    private static readonly Regex PreReleaseVersionHint = new(
        @"(?i)(snapshot|pre-?release|pre\d|-pre|rc\d|-rc|alpha|beta)|\b\d{2}w\d{2}[a-z0-9_]*\b",
        RegexOptions.Compiled);

    public static string LabelForCategory(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return string.Empty;
        }

        var trimmed = category.Trim();
        if (CategoryNames.TryGetValue(trimmed, out var known))
        {
            return known;
        }

        var words = trimmed.Replace('-', ' ').Replace('_', ' ').Trim();
        if (words.Length == 0)
        {
            return trimmed;
        }

        return char.ToUpper(words[0], CultureInfo.InvariantCulture) + words[1..];
    }

    public static string LabelForLoader(string? loader)
    {
        if (string.IsNullOrWhiteSpace(loader))
        {
            return string.Empty;
        }

        var trimmed = loader.Trim();
        if (LoaderNames.TryGetValue(trimmed, out var known))
        {
            return known;
        }

        var words = trimmed.Replace('-', ' ').Replace('_', ' ').Trim();
        if (words.Length == 0)
        {
            return trimmed;
        }

        return char.ToUpper(words[0], CultureInfo.InvariantCulture) + words[1..];
    }

    public static IReadOnlyList<string> CategoryLabels(IEnumerable<string>? categories)
    {
        if (categories is null)
        {
            return [];
        }

        return categories
            .Where(category => !string.IsNullOrWhiteSpace(category))
            .Select(LabelForCategory)
            .Where(category => !string.IsNullOrWhiteSpace(category))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string CategoriesLine(IEnumerable<string>? categories, int maxItems = 4)
    {
        var labels = CategoryLabels(categories);
        if (labels.Count == 0)
        {
            return string.Empty;
        }

        var visible = labels.Take(maxItems).ToList();
        var line = string.Join(" · ", visible);
        if (labels.Count > visible.Count)
        {
            line += $" · +{labels.Count - visible.Count} más";
        }

        return line;
    }

    public static string LoadersLine(IEnumerable<string>? loaders)
    {
        var labels = (loaders ?? [])
            .Where(loader => !string.IsNullOrWhiteSpace(loader))
            .Select(LabelForLoader)
            .Where(loader => !string.IsNullOrWhiteSpace(loader))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return labels.Count == 0 ? "No especificado" : string.Join(" · ", labels);
    }

    public static string GameVersionsLine(IReadOnlyList<string>? versions, int maxItems = 8)
    {
        var labels = (versions ?? [])
            .Where(version => !string.IsNullOrWhiteSpace(version))
            .ToList();
        if (labels.Count == 0)
        {
            return "No especificado";
        }

        var stable = labels
            .Where(version => !PreReleaseVersionHint.IsMatch(version))
            .ToList();
        var pool = stable.Count > 0 ? stable : labels;
        var latest = pool
            .OrderByDescending(version => Version.TryParse(version, out var parsed) ? parsed : new Version(0, 0))
            .ThenByDescending(version => version, StringComparer.OrdinalIgnoreCase)
            .Take(maxItems)
            .ToList();
        var line = string.Join(", ", latest);
        if (pool.Count > latest.Count)
        {
            line += $" y {pool.Count - latest.Count} más";
        }

        return line;
    }

    public static string EnvironmentLine(ContentProjectInfo info)
    {
        var client = LabelForSide(info.ClientSide);
        var server = LabelForSide(info.ServerSide);
        if (string.IsNullOrWhiteSpace(client) && string.IsNullOrWhiteSpace(server))
        {
            return string.Empty;
        }

        return $"Cliente: {(string.IsNullOrWhiteSpace(client) ? "No especificado" : client)} · Servidor: {(string.IsNullOrWhiteSpace(server) ? "No especificado" : server)}";
    }

    private static string LabelForSide(string? side)
    {
        return side?.Trim().ToLowerInvariant() switch
        {
            "required" => "Requerido",
            "optional" => "Opcional",
            "unsupported" => "No compatible",
            null or "" => string.Empty,
            _ => side,
        };
    }

    public static string DescriptionToText(string? body, string? fallback, int maxLength = 7000)
    {
        var source = !string.IsNullOrWhiteSpace(body) ? body : fallback ?? string.Empty;
        if (string.IsNullOrWhiteSpace(source))
        {
            return string.Empty;
        }

        if (source.Length > 50000)
        {
            source = source[..50000];
        }

        var text = Regex.Replace(source, @"<!--.*?-->", " ", RegexOptions.Singleline);
        text = Regex.Replace(text, @"<(script|style)\b[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        text = CompiledImageLink.Replace(text, " ");
        text = CompiledImage.Replace(text, " ");
        text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</(p|div|h[1-6]|li|tr|section|article)>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<[^>]+>", " ");
        text = WebUtility.HtmlDecode(text);
        text = CompiledLink.Replace(text, "$1");
        text = Regex.Replace(text, @"(?m)^\s{0,3}#{1,6}\s*", string.Empty);
        text = Regex.Replace(text, @"(?m)^\s*>\s?", string.Empty);
        text = Regex.Replace(text, @"(?m)^\s*[-*+]\s+", "• ");
        text = Regex.Replace(text, @"(?m)^\s*\d+\.\s+", "• ");
        text = Regex.Replace(text, @"(?m)^\s*([-*_])(\s*\1){2,}\s*$", string.Empty);
        text = Regex.Replace(text, @"(?m)^\s*```.*$", string.Empty);
        text = text.Replace("**", string.Empty).Replace("~~", string.Empty).Replace("`", string.Empty);
        text = Regex.Replace(text, @"__([^_\n]+)__", "$1");
        text = Regex.Replace(text, @"(?<!\w)_([^_\n]+)_(?!\w)", "$1");
        text = text.Replace("*", string.Empty);
        text = Regex.Replace(text, @"[ \t]+", " ");
        text = Regex.Replace(text, @"[ ]+\n", "\n");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        text = text.Trim();

        if (text.Length > maxLength)
        {
            var cut = text.LastIndexOfAny([' ', '\n', '.', ',', ';'], maxLength - 1);
            if (cut < maxLength * 3 / 4)
            {
                cut = maxLength - 1;
            }

            text = text[..cut].TrimEnd() + "…";
        }

        return text;
    }
}
