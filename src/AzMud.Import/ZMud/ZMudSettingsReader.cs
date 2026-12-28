using System.Globalization;
using AzMud.Core.Model;
using AzMud.Import.Cmud;
using AzMud.Import.Text;

namespace AzMud.Import.ZMud;

/// <summary>
/// Imports a zMUD binary settings file (<c>*.MUD</c>, decoded by <see cref="ZMudSettingsFile"/>) as cMUD converts one
/// (help, "Importing zMUD files"; KB 2622): the settings become cMUD settings in their classes, aliases get Auto
/// Append (KB 2681), the special aliases become events (KB 2736), the scripts are rewritten from zMUD syntax by
/// <see cref="ZMudScriptConverter"/>, and the result has a <see cref="SettingsImportResult.CompatibilityReport"/>.
/// </summary>
public static class ZMudSettingsReader
{
    /// <summary>Reads a <c>.MUD</c> file.</summary>
    /// <exception cref="SettingsImportException">The file is not a zMUD settings file this reader understands.</exception>
    public static SettingsImportResult ReadFile(string path)
    {
        ZMudSettingsFile file;
        try
        {
            file = ZMudSettingsFile.Read(path);
        }
        catch (FormatException ex)
        {
            throw new SettingsImportException($"{Path.GetFileName(path)}: {ex.Message}", path, ex);
        }
        return Convert(file, path, Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>Converts decoded zMUD settings into a profile.</summary>
    public static SettingsImportResult Convert(ZMudSettingsFile file, string? sourcePath = null, string? profileName = null)
    {
        var profile = new Profile { Name = profileName ?? "Imported" };
        var w = new ImportWarningList();
        var report = new CompatibilityReport { SourcePath = sourcePath };
        new Builder(profile, w, report).Build(file);
        return new SettingsImportResult(SettingsFormat.ZMudSettings, sourcePath, profile, new CmudProfileData(), w)
        {
            CompatibilityReport = report,
        };
    }

    /// <summary>The zMUD key name for a virtual-key code and a Delphi <c>TShiftState</c> byte (1 Shift, 2 Alt, 4 Ctrl).</summary>
    public static string? KeyName(int virtualKey, int shift)
    {
        var mods = KeyModifiers.None;
        if ((shift & 1) != 0) mods |= KeyModifiers.Shift;
        if ((shift & 2) != 0) mods |= KeyModifiers.Alt;
        if ((shift & 4) != 0) mods |= KeyModifiers.Ctrl;
        return KeyNames.FromShortcut(virtualKey | (int)mods);
    }

    private sealed class Builder(Profile p, ImportWarningList w, CompatibilityReport report)
    {
        private string _setting = "";
        private int _autoAppended;

        public void Build(ZMudSettingsFile f)
        {
            var conv = new ZMudScriptConverter((kind, message) => Issue(kind, _setting, message));
            Classes(f);
            foreach (var m in f.Macros) Macro(m, conv);
            foreach (var a in f.Aliases) Alias(a, conv);
            foreach (var v in f.Variables) Variable(v, conv);
            foreach (var path in f.Paths)
            {
                var item = Folder(path.Class).Add(new PathSetting { Name = path.Name, Speedwalk = path.Value });
                item.Enabled = path.Enabled;
            }
            foreach (var t in f.Triggers) Trigger(t, conv);
            foreach (var d in f.Directions) Direction(d);
            foreach (var b in f.Buttons) Button(b, conv);
            foreach (var status in f.StatusLines.Where(l => l.Expression.Length > 0))
            {
                var item = Folder(status.Class).Add(new StatusBarItem { Expression = status.Expression, Enabled = status.Enabled });
                if (status.Comment.Length > 0) item.Comment = status.Comment;
            }

            if (_autoAppended > 0)
                Issue(CompatibilityIssueKind.Converted, _autoAppended == 1 ? "1 alias" : $"{_autoAppended} aliases",
                    "Auto Append turned on, as cMUD does for aliases imported from zMUD: zMUD appended the arguments an alias does not use (#alias k {kill}: \"k Zugg\" sends \"kill Zugg\").");
            foreach (var name in conv.ToggledNames)
            {
                if (name.Length == 0 || name.StartsWith('@') || name.StartsWith('%')) continue;
                if (p.FindClassByName(name) is not null || p.Root.Descendants().Any(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))) continue;
                Issue(CompatibilityIssueKind.Warning, $"#T+/#T- {name}",
                    $"no class \"{name}\" is defined here. zMUD's #T+ created a missing class; cMUD's never does: create it with #CLASS {name} 1.");
            }
            foreach (var u in f.UnknownBytes) w.Info(ImportWarningCodes.UnverifiedBits, u);
            w.Info(ImportWarningCodes.Skipped,
                "The child windows, colours, speed menu, tab completion words and preferences of a zMUD settings file are not imported.");
        }

        private void Issue(CompatibilityIssueKind kind, string setting, string message)
        {
            report.Add(new CompatibilityIssue(kind, setting, message));
            var text = setting + ": " + message;
            switch (kind)
            {
                case CompatibilityIssueKind.Converted: w.Info(ImportWarningCodes.ZMudConverted, text); break;
                case CompatibilityIssueKind.Warning: w.Warn(ImportWarningCodes.ZMudCompatibility, text); break;
                default: w.Info(ImportWarningCodes.ZMudNote, text); break;
            }
        }

        /// <summary>Converts a script from zMUD syntax; issues are reported against <paramref name="item"/>.</summary>
        private string Conv(ZMudScriptConverter conv, string script, string item, bool input = false)
        {
            if (script.Length == 0) return script;
            if (_setting != item) conv.Reset();
            _setting = item;
            return conv.ConvertScript(script, input);
        }

        /// <summary>The class folder for zMUD's class path (<c>System|Keypad</c>); created when the file does not define it.</summary>
        private ClassFolder Folder(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return p.Root;
            var folder = p.Root;
            foreach (var part in path.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                folder = folder.FindClass(part) ?? folder.Add(new ClassFolder { Name = part });
            return folder;
        }

        private void Classes(ZMudSettingsFile f)
        {
            foreach (var c in f.Classes)
            {
                // The name is the full path; Parent repeats all but its last part.
                var path = c.Name.Contains('|') || c.Parent.Length == 0 ? c.Name : c.Parent + "|" + c.Name;
                var folder = Folder(path);
                folder.Enabled = c.Enabled;
                var flags = ClassFlags.None;
                if (c.EnableOnConnect) flags |= ClassFlags.EnableOnConnect;
                if (c.DisableOnConnect) flags |= ClassFlags.DisableOnConnect;
                folder.Flags = flags;
                if (c.Comment.Length > 0) folder.Comment = c.Comment;
            }
        }

        private void Macro(ZMudMacroRecord m, ZMudScriptConverter conv)
        {
            var name = KeyName(m.VirtualKey, m.Shift);
            if (name is null)
            {
                w.Warn(ImportWarningCodes.UnknownSubkind, $"key code {m.VirtualKey} (shift {m.Shift}) has no zMUD key name; the macro \"{m.Value}\" is skipped.");
                return;
            }
            var macro = Folder(m.Class).Add(new Macro { Key = name });
            macro.Script = Conv(conv, m.Value, $"key \"{name}\"");
            var o = MacroOptions.None;
            if (m.Send) o |= MacroOptions.Send;
            if (m.DaisyChain) o |= MacroOptions.DaisyChain;
            macro.Options = o;
            macro.Enabled = m.Enabled;
        }

        private void Alias(ZMudAliasRecord a, ZMudScriptConverter conv)
        {
            var folder = Folder(a.Class);
            if (ZScriptTextReader.SpecialAliases.TryGetValue(a.Name, out var eventName))
            {
                var ev = folder.Add(new EventSetting { EventName = eventName });
                ev.Script = Conv(conv, a.Value, $"alias \"{a.Name}\"");
                ev.Enabled = a.Enabled;
                if (a.Comment.Length > 0) ev.Comment = a.Comment;
                Issue(CompatibilityIssueKind.Converted, $"alias \"{a.Name}\"", $"zMUD's special alias became an {eventName} event (cMUD replaced the special aliases with events).");
                return;
            }
            var al = folder.Add(new Alias { Name = a.Name, AutoAppend = true });
            al.Script = Conv(conv, a.Value, $"alias \"{a.Name}\"");
            al.Enabled = a.Enabled;
            if (a.Comment.Length > 0) al.Comment = a.Comment;
            _autoAppended++;
        }

        private void Variable(ZMudVariableRecord v, ZMudScriptConverter conv)
        {
            var item = Folder(v.Class).Add(new Variable { Name = v.Name, Value = v.Value });
            item.Enabled = v.Enabled;
            if (v.UseDefault)
            {
                item.UseDefault = true;
                item.DefaultValue = v.Default;
            }
            else if (v.Default.Length > 0) item.DefaultValue = v.Default;
            if (v.Value.Length > 1 && v.Value[0] == '[' && v.Value[^1] == ']')
            {
                // zMUD's [expr] immediate evaluation (KB 2623): cMUD's (expr).
                _setting = $"variable \"{v.Name}\"";
                conv.Reset();
                item.Value = "(" + conv.ConvertExpression(v.Value[1..^1]) + ")";
                Issue(CompatibilityIssueKind.Converted, _setting, "zMUD's [expr] immediate evaluation changed to (expr); the value is stored as that text until a script evaluates it.");
            }
        }

        private void Trigger(ZMudTriggerRecord t, ZMudScriptConverter conv)
        {
            var folder = Folder(t.Class);
            var type = Enum.IsDefined(typeof(CmudTriggerStateType), t.Type) ? (CmudTriggerStateType)t.Type : CmudTriggerStateType.Pattern;
            if (type != (CmudTriggerStateType)t.Type)
                w.Warn(ImportWarningCodes.UnknownSubkind, $"trigger \"{t.Pattern}\" has the unknown type {t.Type}; imported as a pattern trigger.");
            var label = $"trigger \"{t.Pattern}\"";
            if (type == CmudTriggerStateType.Alarm)
            {
                var al = folder.Add(new Alarm { TimeSpec = t.Pattern });
                al.Script = Conv(conv, t.Value, label);
                al.Enabled = t.Enabled;
                return;
            }
            var core = CmudCodec.ToCoreTriggerType(type, out _);
            var trigger = folder.Add(new Trigger { Pattern = t.Pattern, TriggerType = core });
            var flags = TriggerFlags.None;
            if (t.OnNewline) flags |= TriggerFlags.OnLine;
            if (t.OnPrompt) flags |= TriggerFlags.OnPrompt;
            if (t.CaseSensitive) flags |= TriggerFlags.CaseSensitive;
            if (t.Verbatim) flags |= TriggerFlags.Verbatim;
            if (t.MatchColor) flags |= TriggerFlags.MatchColor;
            if (!t.TriggerOnTrigger) flags |= TriggerFlags.NoTriggerOnTrigger;
            trigger.Flags = flags;
            trigger.LineColor = t.LineColor?.ToString(CultureInfo.InvariantCulture);
            if (t.Regex || type == CmudTriggerStateType.Regex) trigger.PatternType = TriggerPatternType.Regex;
            if (core == TriggerConditionType.Expression)
            {
                _setting = label;
                conv.Reset();
                trigger.Pattern = conv.ConvertExpression(t.Pattern);
            }
            trigger.Script = Conv(conv, t.Value, label, input: core == TriggerConditionType.CommandInput);
            trigger.Enabled = t.Enabled;
        }

        private void Direction(ZMudDirectionRecord d)
        {
            var dir = Folder(d.Class).Add(new DirectionSetting
            {
                Character = d.Character.ToString(),
                ReverseCharacter = d.Reverse is '\0' or ' ' ? null : d.Reverse.ToString(),
                MapDirection = Enum.IsDefined(typeof(MapDirection), d.MapDirection) ? CmudCodec.ToCoreDirection((MapDirection)d.MapDirection) : null,
            });
            dir.Commands.AddRange(StringList.Parse(d.Value));
            dir.Enabled = d.Enabled;
        }

        private void Button(ZMudButtonRecord b, ZMudScriptConverter conv)
        {
            var label = $"button \"{(b.Caption.Length > 0 ? b.Caption : b.OnCaption)}\"";
            var folder = Folder(b.Class);
            var script = Conv(conv, b.Value, label);
            SettingItem item;
            if (b.Gauge)
            {
                var gauge = folder.Add(new Gauge
                {
                    Caption = b.Caption, ValueExpression = b.Text3, MaxExpression = b.GaugeMax,
                    LowExpression = b.GaugeLow.Length > 0 ? b.GaugeLow : null, Color = Number(b.GaugeColor),
                });
                // zMUD fills the bar in the button's own colour; the colour in the gauge record is that of the empty part.
                ZMudColors.SetButtonColor(gauge, b.OffColor, "gauge.backColor");
                if (gauge.GetExtension("gauge.backColor") is { } bar)
                {
                    gauge.Color = bar;
                    gauge.SetExtension("gauge.backColor", Number(b.GaugeColor));
                }
                gauge.SetExtension("gauge.lowColor", Number(b.GaugeLowColor));
                if (script.Length > 0) gauge.SetExtension(CmudExtensions.GaugeCommand, script);
                if (b.Variable.Length > 0) gauge.SetExtension("button.variable", b.Variable);
                item = gauge;
            }
            else
            {
                var toggle = b.Toggle;
                var button = folder.Add(new Button
                {
                    Type = toggle ? ButtonType.Toggle : ButtonType.Push,
                    Caption = toggle && b.OnCaption.Length > 0 ? b.OnCaption : b.Caption,
                    OffCaption = toggle ? b.Caption : null,
                    Variable = b.Variable.Length > 0 ? b.Variable : null,
                    Script = script,
                });
                if (toggle) button.OffScript = Conv(conv, b.OffValue, label);
                if (b.Text3.Length > 0) button.SetExtension("button.value", b.Text3);
                // A push button has one colour, which %btncol changes: button.color.
                if (toggle && b.OnColor != 0)
                {
                    ZMudColors.SetButtonColor(button, b.OnColor, "button.color");
                    ZMudColors.SetButtonColor(button, b.OffColor, "button.offColor");
                }
                else ZMudColors.SetButtonColor(button, b.OffColor, "button.color");
                item = button;
            }
            item.Name = b.Id;
            item.Enabled = b.Enabled;
            if (b.Comment.Length > 0) item.Comment = b.Comment;
            if (b.Image.Length > 0) item.SetExtension("button.image", b.Image);
            if (b.Panel != 1) item.SetExtension("button.panel", Number(b.Panel));
            if (!b.AutoSize)
            {
                item.SetExtension("button.autoSize", "false");
                item.SetExtension("button.width", Number(b.Width));
                item.SetExtension("button.height", Number(b.Height));
            }
            if (!b.AutoPosition)
            {
                item.SetExtension("button.autoPos", "false");
                item.SetExtension("button.left", Number(b.Left));
                item.SetExtension("button.top", Number(b.Top));
            }
            var options = new List<string>();
            if (b.Explore) options.Add("Explore");
            if (b.Stack) options.Add("Stack");
            if (b.Inset) options.Add("Inset");
            if (options.Count > 0) item.SetExtension("button.options", string.Join('|', options));
        }

        private static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
