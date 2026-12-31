using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace CommandHelper.Core
{
    internal static class UserCustomJsonParser
    {
        public static UserCommandsLoadResult Parse(string json, out List<CommandSpec> specs)
        {
            specs = new List<CommandSpec>();
            if (string.IsNullOrWhiteSpace(json))
            {
                return new UserCommandsLoadResult(succeeded: true, 0, 0, 0);
            }

            List<string> warnings = new List<string>();
            int disabledCount = 0;

            try
            {
                JToken rootToken = JToken.Parse(json);
                JObject rootObj = rootToken as JObject;
                if (rootObj == null)
                {
                    warnings.Add("custom_commands.json root must be a JSON object ({ ... }).");
                    return new UserCommandsLoadResult(succeeded: false, 0, 0, 0, warnings);
                }

                Dictionary<string, CommandSpec> primaryByName = new Dictionary<string, CommandSpec>(StringComparer.OrdinalIgnoreCase);
                List<CommandSpec> orderedPrimary = new List<CommandSpec>();
                List<(string alias, CommandSpec primary)> pendingAliases = new List<(string, CommandSpec)>();

                // Pass 1: primary entries (aliases never shadow primary entries)
                foreach (JProperty prop in rootObj.Properties())
                {
                    if (string.IsNullOrWhiteSpace(prop.Name) || prop.Name.StartsWith("_", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    JObject cmdObj = prop.Value as JObject;
                    if (cmdObj == null)
                    {
                        warnings.Add($"Entry '{prop.Name}' must be a JSON object; skipped.");
                        continue;
                    }

                    string name = CommandSpec.NormalizeCommandName(prop.Name);
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    bool enabled = ReadBool(cmdObj, "Enabled", defaultValue: true);
                    if (!enabled)
                    {
                        disabledCount++;
                        continue;
                    }

                    string description = ReadString(cmdObj, "Description", string.Empty).Trim();
                    string syntax = ReadString(cmdObj, "Syntax", string.Empty).Trim();
                    string separatorRaw = ReadString(cmdObj, "Separator", " ");
                    char separator = separatorRaw == "/" ? '/' : ' ';
                    List<string> rawSlots = ParseStringList(cmdObj["Args"]);
                    ArgumentSlot[] slots = ArgumentSlot.ParseDslList(rawSlots);
                    bool requiresCheats = ReadBool(cmdObj, "RequiresCheats", defaultValue: false);
                    int priority = Math.Max(0, Math.Min(300, ReadInt(cmdObj, "Priority", defaultValue: 70)));

                    if (string.IsNullOrEmpty(syntax))
                    {
                        syntax = rawSlots.Count > 0 ? BuildDefaultSyntax(name, separator, rawSlots) : name;
                    }

                    bool takesArgs = CommandSpec.InferTakesArguments(syntax, slots);
                    CommandSpec spec = new CommandSpec(
                        name: name,
                        syntax: syntax,
                        description: description,
                        source: CommandSource.UserCustom,
                        separator: separator,
                        slots: slots,
                        optionalLeadingPlayer: OptionalLeadingPlayerMode.None,
                        requiresCheats: requiresCheats,
                        takesArguments: takesArgs,
                        priority: priority);

                    if (primaryByName.ContainsKey(name))
                    {
                        for (int i = 0; i < orderedPrimary.Count; i++)
                        {
                            if (string.Equals(orderedPrimary[i].Name, name, StringComparison.OrdinalIgnoreCase))
                            {
                                orderedPrimary[i] = spec;
                                break;
                            }
                        }
                    }
                    else
                    {
                        orderedPrimary.Add(spec);
                    }

                    primaryByName[name] = spec;

                    List<string> aliases = ParseStringList(cmdObj["Aliases"]);
                    for (int i = 0; i < aliases.Count; i++)
                    {
                        string alias = CommandSpec.NormalizeCommandName(aliases[i]);
                        if (!string.IsNullOrEmpty(alias)
                            && !string.Equals(alias, name, StringComparison.OrdinalIgnoreCase))
                        {
                            pendingAliases.Add((alias, spec));
                        }
                    }
                }

                specs.AddRange(orderedPrimary);

                // Pass 2: aliases (skip any collision with primary names or earlier aliases)
                HashSet<string> usedNames = new HashSet<string>(primaryByName.Keys, StringComparer.OrdinalIgnoreCase);
                int aliasCount = 0;
                for (int i = 0; i < pendingAliases.Count; i++)
                {
                    string alias = pendingAliases[i].alias;
                    if (!usedNames.Add(alias))
                    {
                        continue;
                    }

                    specs.Add(CommandSpec.CreateAlias(pendingAliases[i].primary, alias));
                    aliasCount++;
                }

                return new UserCommandsLoadResult(
                    succeeded: true,
                    loadedPrimaryCount: orderedPrimary.Count,
                    loadedAliasCount: aliasCount,
                    disabledCount: disabledCount,
                    warnings: warnings);
            }
            catch (Exception ex)
            {
                specs.Clear();
                warnings.Add($"Failed to parse custom_commands.json: {ex.Message}");
                return new UserCommandsLoadResult(succeeded: false, 0, 0, disabledCount, warnings);
            }
        }

        private static List<string> ParseStringList(JToken token)
        {
            List<string> results = new List<string>();
            if (token == null || token.Type == JTokenType.Null)
            {
                return results;
            }

            if (token is JArray array)
            {
                for (int i = 0; i < array.Count; i++)
                {
                    string val = array[i]?.ToString()?.Trim();
                    if (!string.IsNullOrEmpty(val))
                    {
                        results.Add(val);
                    }
                }
                return results;
            }

            string raw = token.ToString();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return results;
            }

            string[] parts = raw.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (!string.IsNullOrEmpty(part))
                {
                    results.Add(part);
                }
            }

            return results;
        }

        private static bool ReadBool(JObject obj, string key, bool defaultValue)
        {
            JToken tok = obj[key];
            if (tok == null)
            {
                return defaultValue;
            }

            if (tok.Type == JTokenType.Boolean)
            {
                return tok.Value<bool>();
            }

            return bool.TryParse(tok.ToString(), out bool parsed) ? parsed : defaultValue;
        }

        private static int ReadInt(JObject obj, string key, int defaultValue)
        {
            JToken tok = obj[key];
            if (tok == null)
            {
                return defaultValue;
            }

            if (tok.Type == JTokenType.Integer)
            {
                return tok.Value<int>();
            }

            return int.TryParse(tok.ToString(), out int parsed) ? parsed : defaultValue;
        }

        private static string ReadString(JObject obj, string key, string defaultValue)
        {
            JToken tok = obj[key];
            if (tok == null || tok.Type == JTokenType.Null)
            {
                return defaultValue;
            }

            return tok.ToString() ?? defaultValue;
        }

        private static string BuildDefaultSyntax(string name, char separator, List<string> argSlots)
        {
            string sepStr = separator == '/' ? "/" : " ";
            string[] formatted = new string[argSlots.Count];
            for (int i = 0; i < argSlots.Count; i++)
            {
                formatted[i] = $"<{argSlots[i]}>";
            }

            return $"{name} {string.Join(sepStr, formatted)}";
        }
    }
}
