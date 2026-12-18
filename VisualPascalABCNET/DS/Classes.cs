// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace VisualPascalABC
{

    public class Form1StringResources
    {
        public static readonly string Prefix = "VP_MF_";
        public static string Get(string key)
        {
            return PascalABCCompiler.StringResources.Get(Prefix + key);
        }
        public static void SetTextForAllControls(Control c)
        {
            PascalABCCompiler.StringResources.SetTextForAllObjects(c, Prefix);
        }
    }
    public class RuntimeExceptionsStringResources
    {
        public static readonly string Prefix = "RUNTIME_EXCEPTION";
        private const string RussianPrefix = "RUNTIME_NET_RU_";

        public static string Get(string key)
        {
            string res = PascalABCCompiler.StringResources.Get(Prefix + key);
            if (res != Prefix + key)
                return res;
            if (string.IsNullOrEmpty(key) || PascalABCCompiler.StringResourcesLanguage.CurrentTwoLetterISO != "ru")
                return key;

            // ArgumentException appends the parameter name differently on .NET and Mono.
            string message = key;
            string suffix = "";
            const string parameter = " (Parameter '";
            int index = key.LastIndexOf(parameter, StringComparison.Ordinal);
            if (index > 0 && key.EndsWith("')", StringComparison.Ordinal))
            {
                message = key.Substring(0, index);
                suffix = key.Substring(index + parameter.Length, key.Length - index - parameter.Length - 2);
            }
            else
            {
                const string monoParameter = "\nParameter name: ";
                index = key.LastIndexOf(monoParameter, StringComparison.Ordinal);
                if (index > 0)
                {
                    message = key.Substring(0, index).TrimEnd('\r');
                    suffix = key.Substring(index + monoParameter.Length);
                }
            }

            string translation = Translate(message);
            if (translation == null)
                return key;
            if (message == key)
                return translation;
            string format = PascalABCCompiler.StringResources.Get(RussianPrefix + "ParameterSuffix");
            return format == RussianPrefix + "ParameterSuffix" ? key : translation + format.Replace("{0}", suffix);
        }

        private static string Translate(string message)
        {
            string lookup = RussianPrefix + "TEXT_" + message;
            string exact = PascalABCCompiler.StringResources.Get(lookup);
            if (exact != lookup)
                return exact;

            // The English placeholders are consecutive. Russian may reorder them.
            for (int i = 0; ; i++)
            {
                string name = RussianPrefix + "Template" + i;
                string entry = PascalABCCompiler.StringResources.Get(name);
                if (entry == name)
                    return null;
                int tab = entry.IndexOf('\t');
                int first = entry.IndexOf('{');
                if (first < 0 || first >= tab || string.CompareOrdinal(message, 0, entry, 0, first) != 0)
                    continue;

                string[] parts = Regex.Split(entry.Substring(0, tab), @"\{[0-9]\}");
                string end = parts[parts.Length - 1];
                if (!message.EndsWith(end, StringComparison.Ordinal) || first + end.Length > message.Length)
                    continue;
                string[] values = new string[parts.Length - 1];
                int start = first;
                for (int j = 0; j < values.Length; j++)
                {
                    int next = j == values.Length - 1 ? message.Length - end.Length
                        : message.IndexOf(parts[j + 1], start, StringComparison.Ordinal);
                    if (next < start)
                        break;
                    values[j] = message.Substring(start, next - start);
                    start = next + parts[j + 1].Length;
                }
                if (values[values.Length - 1] != null)
                {
                    try { return string.Format(entry.Substring(tab + 1), values); }
                    catch (FormatException) { return null; }
                }
            }
        }
    }



}
