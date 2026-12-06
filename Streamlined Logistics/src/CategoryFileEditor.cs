using System;
using System.Collections.Generic;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace StreamlinedLogistics;

/// <summary>
/// Changes to chestsort_categories.json made from the Categories tab (since 1.2.6): add, rename and delete a category of the player's
/// own, choose its group, and put an item in it or take it out. Each takes the file's text and gives the new text, or false with the
/// reason. Everything else in the file (its readme, the other categories, their words and "rest") is kept, in its order.
/// </summary>
public static class CategoryFileEditor
{
    /// <summary>The longest name a category can be given here.</summary>
    public const int MaxNameLength = 40;

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Adds an empty category under <paramref name="group"/> (<see cref="CategoryTree.CustomGroup"/> or "": no "group" field).</summary>
    public static bool TryAdd(string text, string name, string group, out string result, out string error)
    {
        return Edit(text, out result, out error, categories =>
        {
            string clean = CleanName(name);
            string? problem = NameProblem(categories, clean, null);
            if (problem != null)
            {
                return problem;
            }
            var category = new JsonObject { ["words"] = new JsonArray(), ["items"] = new JsonArray() };
            SetGroupOf(category, group);
            categories[clean] = category;
            return null;
        });
    }

    /// <summary>Renames a category, keeping its place in the file and its content.</summary>
    public static bool TryRename(string text, string name, string newName, out string result, out string error)
    {
        return Edit(text, out result, out error, categories =>
        {
            string? key = KeyOf(categories, name);
            if (key == null)
            {
                return $"there is no category \"{name}\"";
            }
            string clean = CleanName(newName);
            string? problem = NameProblem(categories, clean, key);
            if (problem != null)
            {
                return problem;
            }
            var entries = new List<KeyValuePair<string, JsonNode?>>();
            foreach (KeyValuePair<string, JsonNode?> entry in categories)
            {
                entries.Add(entry);
            }
            categories.Clear();
            foreach (KeyValuePair<string, JsonNode?> entry in entries)
            {
                categories[entry.Key == key ? clean : entry.Key] = entry.Value;
            }
            return null;
        });
    }

    /// <summary>Deletes a category.</summary>
    public static bool TryDelete(string text, string name, out string result, out string error)
    {
        return Edit(text, out result, out error, categories =>
        {
            string? key = KeyOf(categories, name);
            if (key == null)
            {
                return $"there is no category \"{name}\"";
            }
            categories.Remove(key);
            return null;
        });
    }

    /// <summary>Sets the group a category shows under; <see cref="CategoryTree.CustomGroup"/> or "" removes the "group" field.</summary>
    public static bool TrySetGroup(string text, string name, string group, out string result, out string error)
    {
        return Edit(text, out result, out error, categories =>
        {
            if (CategoryOf(categories, name) is not { } category)
            {
                return $"there is no category \"{name}\"";
            }
            SetGroupOf(category, group);
            return null;
        });
    }

    /// <summary>
    /// Puts an item (by its debug name) in a category, or takes it out. In: a "-name" entry for it goes and the name is added, unless
    /// the category already takes it. Out: its own entry goes, and when a pattern still takes it ("Material_*"), a "-name" entry is added.
    /// </summary>
    public static bool TrySetItem(string text, string name, string debugName, bool isIn, out string result, out string error)
    {
        return Edit(text, out result, out error, categories =>
        {
            if (CategoryOf(categories, name) is not { } category)
            {
                return $"there is no category \"{name}\"";
            }
            string item = debugName.Trim();
            if (item.Length == 0)
            {
                return "the item has no name the file can use";
            }
            if (category["items"] is not JsonArray items)
            {
                items = new JsonArray();
                category["items"] = items;
            }
            for (int index = items.Count - 1; index >= 0; index--)
            {
                string? entry = items[index] is JsonValue value && value.TryGetValue(out string? itemEntry) ? itemEntry.Trim() : null;
                if (entry != null && (string.Equals(entry, item, StringComparison.OrdinalIgnoreCase) || string.Equals(entry, "-" + item, StringComparison.OrdinalIgnoreCase)))
                {
                    items.RemoveAt(index);
                }
            }
            if (Takes(items, item) != isIn)
            {
                items.Add(isIn ? item : "-" + item);
            }
            return null;
        });
    }

    /// <summary>True when a category's items list takes this debug name, as <see cref="CategoryTable"/> reads it (the last match wins).</summary>
    private static bool Takes(JsonArray items, string debugName)
    {
        string name = debugName.ToLowerInvariant();
        bool isIn = false;
        foreach (JsonNode? node in items)
        {
            if (node is not JsonValue value || !value.TryGetValue(out string? entry))
            {
                continue;
            }
            entry = entry.Trim();
            bool removes = entry.StartsWith('-');
            if (removes)
            {
                entry = entry[1..].Trim();
            }
            if (entry.Length > 0 && CategoryTable.WildcardMatch(entry.ToLowerInvariant(), name))
            {
                isIn = !removes;
            }
        }
        return isIn;
    }

    /// <summary>A name as it is saved: inner runs of spaces made one, no outer spaces.</summary>
    public static string CleanName(string? name)
    {
        return string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string? NameProblem(JsonObject categories, string clean, string? renamed)
    {
        if (clean.Length == 0)
        {
            return "type a name first";
        }
        if (clean.Length > MaxNameLength)
        {
            return $"a name has at most {MaxNameLength} characters";
        }
        if (clean.StartsWith('-') || clean.StartsWith('_'))
        {
            return "a name can't start with - or _";
        }
        string? existing = KeyOf(categories, clean);
        if (existing != null && existing != renamed)
        {
            return $"there is already a category \"{existing}\"";
        }
        if (categories.Count >= CategoryTable.MaxCategories && renamed == null)
        {
            return $"the file already has {CategoryTable.MaxCategories} categories, the most it can have";
        }
        return null;
    }

    private static void SetGroupOf(JsonObject category, string group)
    {
        string clean = CleanName(group);
        if (clean.Length == 0 || string.Equals(clean, CategoryTree.CustomGroup, StringComparison.OrdinalIgnoreCase))
        {
            category.Remove("group");
        }
        else
        {
            category["group"] = clean;
        }
    }

    private static string? KeyOf(JsonObject categories, string name)
    {
        string clean = CleanName(name);
        foreach (KeyValuePair<string, JsonNode?> entry in categories)
        {
            if (string.Equals(CleanName(entry.Key), clean, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Key;
            }
        }
        return null;
    }

    private static JsonObject? CategoryOf(JsonObject categories, string name)
    {
        string? key = KeyOf(categories, name);
        return key != null ? categories[key] as JsonObject : null;
    }

    private static bool Edit(string text, out string result, out string error, Func<JsonObject, string?> change)
    {
        result = text;
        error = "";
        try
        {
            JsonNode? root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (root is not JsonObject document || document["categories"] is not JsonObject categories)
            {
                error = "the file has no \"categories\" object";
                return false;
            }
            string? problem = change(categories);
            if (problem != null)
            {
                error = problem;
                return false;
            }
            result = document.ToJsonString(WriteOptions) + "\n";
            return true;
        }
        catch (Exception problem) when (problem is JsonException or InvalidOperationException or FormatException)
        {
            error = problem.Message;
            return false;
        }
    }
}
