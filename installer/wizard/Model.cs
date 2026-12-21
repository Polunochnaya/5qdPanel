using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace UtilitySetup {
public sealed class Item { public string path; public long size; public string sha256; }
public sealed class Product {
    public string id, name, version, entry;
    public Item[] files;
    // Manifests from the test series omit this field and deserialize as zero.
    public int series;
    public bool CanUpgradeFrom(Product old) {
        return Key==old.Key && (series>old.series || (series==old.series && new Version(version)>=new Version(old.version)));
    }
    [ScriptIgnore] public string Key { get { return Guid.Parse(id).ToString("D"); } }
    [ScriptIgnore] public string Base { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UtilitySetup",Key); } }
    public string Data(bool roaming) {
        return Path.Combine(Environment.GetFolderPath(roaming ? Environment.SpecialFolder.ApplicationData : Environment.SpecialFolder.LocalApplicationData),"UtilityData",Key);
    }
    public void Validate() {
        Guid guid; Version ver;
        if(series<0 || !Guid.TryParseExact(id,"D",out guid) || guid==Guid.Empty || !Version.TryParse(version,out ver) ||
           String.IsNullOrWhiteSpace(name) || name.Length>80 || !Paths.Relative(name) || name.Contains("/") ||
           files==null || files.Length==0 || files.Length>100000 || !Paths.Relative(entry) || !entry.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid product manifest.");
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var f in files) {
            if(f==null || !Paths.Relative(f.path) || !known.Add(f.path) || f.size<0 || f.sha256==null ||
               !System.Text.RegularExpressions.Regex.IsMatch(f.sha256,"^[0-9a-fA-F]{64}$")) throw new InvalidDataException("Invalid file list.");
        }
        foreach(string p in known) for(string d=Path.GetDirectoryName(p);!String.IsNullOrEmpty(d);d=Path.GetDirectoryName(d))
            if(known.Contains(d.Replace('\\','/'))) throw new InvalidDataException("File and folder name collision.");
        if(!known.Contains(entry)) throw new InvalidDataException("Missing entry executable.");
    }
}
public sealed class State {
    public Product product;
    public string directory;
    public bool desktop, menu, startup;
    // Older versions only used the unsuffixed name, represented by zero.
    public int desktopSlot, menuSlot;
    public static string ShortcutName(string name,int slot) {
        return slot==0 ? name : name+" ("+((long)slot+1).ToString(System.Globalization.CultureInfo.InvariantCulture)+")";
    }
}
public static class Paths {
    public static bool Relative(string p) {
        if(String.IsNullOrWhiteSpace(p) || p.Contains("\\") || p.Length>220) return false;
        foreach(var s in p.Split('/')) {
            if(s.Length==0 || s=="." || s==".." || s.EndsWith(".") || s.EndsWith(" ") ||
               s.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
               System.Text.RegularExpressions.Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])([.]|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return false;
        }
        return true;
    }
    public static string Full(string path) {
        if(String.IsNullOrWhiteSpace(path) || !System.Text.RegularExpressions.Regex.IsMatch(path,@"^[A-Za-z]:[\\/]")) throw new IOException("Choose a local absolute path.");
        return Path.GetFullPath(path).TrimEnd('\\');
    }
    public static bool Equal(string a,string b) { return String.Equals(Path.GetFullPath(a).TrimEnd('\\'),Path.GetFullPath(b).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase); }
    public static bool Under(string p,string root) { return Equal(p,root)||Path.GetFullPath(p).StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase); }
    public static void Check(string p) {
        for(string d=Path.GetFullPath(p);d!=null;d=Path.GetDirectoryName(d)) {
            try { if((File.GetAttributes(d)&FileAttributes.ReparsePoint)!=0) throw new IOException("Reparse point: "+d); }
            catch(FileNotFoundException){} catch(DirectoryNotFoundException){}
        }
    }
    public static IEnumerable<string> Walk(string dir) {
        Check(dir);
        foreach(string p in Directory.EnumerateFileSystemEntries(dir)) {
            Check(p);
            if(Directory.Exists(p)) {foreach(var child in Walk(p)) yield return child;} else yield return p;
        }
    }
    public static void EmptyDirs(string dir) {
        Check(dir); if(Directory.Exists(dir)&&!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
    }
    public static string Hash(string p) {
        using(var s=File.OpenRead(p))using(var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();
    }
    public static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=32000000,RecursionLimit=32};
}
public sealed class Package {
    const string PayloadResource = "5qdPanel.Payload.zip";
    readonly Func<Stream> open;
    public Product Product { get; private set; }

    private Package(Func<Stream> openStream) { open = openStream; }

    public static Package Embedded() {
        return Read(delegate {
            var stream = typeof(Package).Assembly.GetManifestResourceStream(PayloadResource);
            if (stream == null) throw new InvalidDataException("В установщике отсутствуют файлы 5qdPanel.");
            return stream;
        });
    }

    // Used by release acceptance tests with isolated product IDs.
    public static Package OpenFile(string path) {
        return Read(delegate { return File.OpenRead(path); });
    }

    private static Package Read(Func<Stream> openStream) {
        var p = new Package(openStream);
        using(var s=p.Stream())using(var z=new ZipArchive(s,ZipArchiveMode.Read)) {
            var e=z.GetEntry("product.json");
            if(e==null || e.Length>16000000)throw new InvalidDataException("Missing or oversized product.json.");
            using(var t=new StreamReader(e.Open(),Encoding.UTF8,true))p.Product=Paths.Json.Deserialize<Product>(t.ReadToEnd());
            p.Product.Validate();
            if(z.Entries.Count!=p.Product.files.Length+1 || z.Entries.Select(x=>x.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=z.Entries.Count) throw new InvalidDataException("Unexpected ZIP entries.");
            foreach(var f in p.Product.files) {var ent=z.GetEntry("app/"+f.path);if(ent==null||ent.Length!=f.size)throw new InvalidDataException("Package mismatch: "+f.path);}
        }
        return p;
    }
    public Stream Stream(){ return open(); }
}
}
