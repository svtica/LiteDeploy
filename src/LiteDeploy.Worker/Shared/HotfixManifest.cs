// -----------------------------------------------------------------------------
// LiteDeploy - part of LiteSuite. Released under The Unlicense (see LICENSE).
// File:    HotfixManifest.cs
// Author:  LiteDeploy contributors
// Date:    2026-12-29
// Purpose: The manifest of a hotfix (hotfix.json, docs/hotfixes.md): files to
//          replace and registry values to write on a computer. Strict reading:
//          an unknown or repeated member is an error, so that a typing mistake
//          never changes what is done. Compiled into LiteDeploy and the worker.
//          Pure logic, unit-tested.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace LiteDeploy
{
    /// <summary>One file of a hotfix.</summary>
    internal sealed class HotfixFile
    {
        /// <summary>File name in the folder of the hotfix.</summary>
        public string Source;
        /// <summary>Full local path on the computer, a variable of HotfixPolicy.Variables allowed at the start.</summary>
        public string Destination;
        public string Sha256;
        /// <summary>O= of the signer; required for a program file.</summary>
        public string Publisher;
        /// <summary>Versions of the file that may be replaced; empty: any.</summary>
        public List<string> ExpectedVersions = new List<string>();
        /// <summary>false: a computer without the file does not have the product (notapplicable).</summary>
        public bool CreateIfMissing;
    }

    /// <summary>A registry value: its type and its data, as text (multiString: one text per line; binary: one hexadecimal text).</summary>
    internal sealed class HotfixData
    {
        public string Type;
        public string[] Data = new string[0];

        public bool SameAs(HotfixData other)
        {
            return other != null && string.Equals(Type, other.Type, StringComparison.OrdinalIgnoreCase) && Data.SequenceEqual(other.Data, StringComparer.Ordinal);
        }

        public override string ToString()
        {
            return Type + " " + string.Join(" | ", Data);
        }
    }

    /// <summary>One registry value of a hotfix: written, or deleted (Value null).</summary>
    internal sealed class HotfixRegistryValue
    {
        /// <summary>HKLM\...</summary>
        public string Key;
        /// <summary>64 or 32.</summary>
        public int View = 64;
        /// <summary>Name of the value; empty: the default value of the key.</summary>
        public string Name = "";
        /// <summary>What to write; null: the value is deleted.</summary>
        public HotfixData Value;

        public string Text { get { return Key + "\\" + (Name.Length == 0 ? "(default)" : Name) + (View == 32 ? " (32-bit)" : ""); } }
    }

    internal sealed class HotfixManifest
    {
        public const string FileName = "hotfix.json";
        public const int MaxBytes = 1024 * 1024;

        public string Id;
        public string Title;
        public string Description = "";
        public List<string> Services = new List<string>();
        public List<HotfixFile> Files = new List<HotfixFile>();
        public List<HotfixRegistryValue> Registry = new List<HotfixRegistryValue>();

        /// <summary>Reads and checks a manifest (HotfixPolicy.Problems); FormatException with the reason when it is refused.</summary>
        public static HotfixManifest Parse(byte[] bytes)
        {
            HotfixManifest m = Read(bytes);
            string problem = HotfixPolicy.Problems(m).FirstOrDefault();
            if (problem != null) throw new FormatException(problem);
            return m;
        }

        static HotfixManifest Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) throw new FormatException("Empty manifest.");
            if (bytes.Length > MaxBytes) throw new FormatException("Manifest too large.");
            XElement root;
            try
            {
                string json = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
                using (XmlDictionaryReader reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), new XmlDictionaryReaderQuotas { MaxDepth = 16, MaxStringContentLength = MaxBytes, MaxArrayLength = MaxBytes }))
                    root = XElement.Load(reader);
            }
            catch (Exception ex) when (ex is XmlException || ex is ArgumentException || ex is InvalidOperationException || ex is FormatException)
            {
                throw new FormatException("Invalid JSON: " + ex.Message);
            }
            Dictionary<string, XElement> o = Members(root, "manifest", "id", "title", "description", "services", "files", "registry");
            HotfixManifest m = new HotfixManifest
            {
                Id = Text(o, "id", ""),
                Title = Text(o, "title", ""),
                Description = Text(o, "description", ""),
                Services = Texts(o, "services")
            };
            foreach (XElement e in Items(o, "files"))
            {
                Dictionary<string, XElement> f = Members(e, "files", "source", "destination", "sha256", "publisher", "expectedVersions", "createIfMissing");
                m.Files.Add(new HotfixFile
                {
                    Source = Text(f, "source", ""),
                    Destination = Text(f, "destination", ""),
                    Sha256 = Text(f, "sha256", ""),
                    Publisher = Text(f, "publisher", ""),
                    ExpectedVersions = Texts(f, "expectedVersions"),
                    CreateIfMissing = Flag(f, "createIfMissing")
                });
            }
            foreach (XElement e in Items(o, "registry"))
            {
                Dictionary<string, XElement> r = Members(e, "registry", "key", "view", "name", "type", "data", "delete");
                HotfixRegistryValue v = new HotfixRegistryValue { Key = Text(r, "key", ""), Name = Text(r, "name", "") };
                if (r.ContainsKey("view"))
                {
                    if (!int.TryParse(r["view"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out v.View)) throw new FormatException("view must be 64 or 32.");
                }
                if (Flag(r, "delete"))
                {
                    if (r.ContainsKey("type") || r.ContainsKey("data")) throw new FormatException(v.Text + ": a deleted value has no type and no data.");
                }
                else
                {
                    if (!r.ContainsKey("type") || !r.ContainsKey("data")) throw new FormatException(v.Text + ": type and data are required (or \"delete\": true).");
                    v.Value = ReadData(v.Text, Text(r, "type", ""), r["data"]);
                }
                m.Registry.Add(v);
            }
            return m;
        }

        static HotfixData ReadData(string what, string type, XElement data)
        {
            List<string> texts;
            if (Kind(data) == "array")
            {
                if (type != HotfixPolicy.MultiString) throw new FormatException(what + ": an array is for multiString only.");
                texts = data.Elements().Select(e => Scalar(e, "data")).ToList();
            }
            else texts = new List<string> { Scalar(data, "data") };
            string problem;
            HotfixData value = HotfixPolicy.MakeData(type, texts, out problem);
            if (value == null) throw new FormatException(what + ": " + problem);
            return value;
        }

        // ---- JSON helpers ---------------------------------------------------------------

        static string Kind(XElement e) { return (string)e.Attribute("type") ?? "string"; }

        static Dictionary<string, XElement> Members(XElement e, string what, params string[] known)
        {
            if (Kind(e) != "object") throw new FormatException(what + ": an object is expected.");
            Dictionary<string, XElement> found = new Dictionary<string, XElement>(StringComparer.Ordinal);
            foreach (XElement child in e.Elements())
            {
                // A member name that is not an XML name is given in the attribute "item"
                string name = (string)child.Attribute("item") ?? child.Name.LocalName;
                if (!known.Contains(name)) throw new FormatException(what + ": unknown member \"" + name + "\".");
                if (found.ContainsKey(name)) throw new FormatException(what + ": \"" + name + "\" given twice.");
                found[name] = child;
            }
            return found;
        }

        static string Scalar(XElement e, string name)
        {
            string kind = Kind(e);
            if (kind != "string" && kind != "number") throw new FormatException(name + ": a text or a number is expected.");
            return e.Value;
        }

        static string Text(Dictionary<string, XElement> o, string name, string missing)
        {
            XElement e;
            if (!o.TryGetValue(name, out e)) return missing;
            if (Kind(e) != "string") throw new FormatException(name + ": a text is expected.");
            return e.Value;
        }

        static bool Flag(Dictionary<string, XElement> o, string name)
        {
            XElement e;
            if (!o.TryGetValue(name, out e)) return false;
            if (Kind(e) != "boolean") throw new FormatException(name + ": true or false is expected.");
            return e.Value == "true";
        }

        static IEnumerable<XElement> Items(Dictionary<string, XElement> o, string name)
        {
            XElement e;
            if (!o.TryGetValue(name, out e)) return new XElement[0];
            if (Kind(e) != "array") throw new FormatException(name + ": an array is expected.");
            return e.Elements();
        }

        static List<string> Texts(Dictionary<string, XElement> o, string name)
        {
            return Items(o, name).Select(e =>
            {
                if (Kind(e) != "string") throw new FormatException(name + ": texts are expected.");
                return e.Value;
            }).ToList();
        }

        /// <summary>The manifest as an indented JSON document (UTF-8, no byte order mark).</summary>
        public byte[] ToBytes()
        {
            using (MemoryStream stream = new MemoryStream())
            {
                using (XmlDictionaryWriter w = JsonReaderWriterFactory.CreateJsonWriter(stream, new UTF8Encoding(false), false, true, "  "))
                {
                    w.WriteStartElement("root");
                    w.WriteAttributeString("type", "object");
                    Write(w, "id", Id);
                    Write(w, "title", Title);
                    if (!string.IsNullOrEmpty(Description)) Write(w, "description", Description);
                    if (Services.Count > 0) Write(w, "services", Services);
                    if (Files.Count > 0)
                    {
                        Start(w, "files", "array");
                        foreach (HotfixFile f in Files)
                        {
                            Start(w, "item", "object");
                            Write(w, "source", f.Source);
                            Write(w, "destination", f.Destination);
                            Write(w, "sha256", f.Sha256);
                            if (!string.IsNullOrEmpty(f.Publisher)) Write(w, "publisher", f.Publisher);
                            if (f.ExpectedVersions.Count > 0) Write(w, "expectedVersions", f.ExpectedVersions);
                            if (f.CreateIfMissing) WriteTrue(w, "createIfMissing");
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    if (Registry.Count > 0)
                    {
                        Start(w, "registry", "array");
                        foreach (HotfixRegistryValue r in Registry)
                        {
                            Start(w, "item", "object");
                            Write(w, "key", r.Key);
                            if (r.View != 64) { Start(w, "view", "number"); w.WriteString(r.View.ToString(CultureInfo.InvariantCulture)); w.WriteEndElement(); }
                            Write(w, "name", r.Name);
                            if (r.Value == null) WriteTrue(w, "delete");
                            else
                            {
                                Write(w, "type", r.Value.Type);
                                if (r.Value.Type == HotfixPolicy.MultiString) Write(w, "data", r.Value.Data);
                                else Write(w, "data", r.Value.Data[0]);
                            }
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                return stream.ToArray();
            }
        }

        static void Start(XmlWriter w, string name, string kind)
        {
            w.WriteStartElement(name);
            w.WriteAttributeString("type", kind);
        }

        static void Write(XmlWriter w, string name, string value) { w.WriteElementString(name, value ?? ""); }

        static void WriteTrue(XmlWriter w, string name)
        {
            Start(w, name, "boolean");
            w.WriteString("true");
            w.WriteEndElement();
        }

        static void Write(XmlWriter w, string name, IEnumerable<string> values)
        {
            Start(w, name, "array");
            foreach (string v in values) w.WriteElementString("item", v);
            w.WriteEndElement();
        }
    }
}
