using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.Serialization.Json;
using BAS.Application;
using BAS.Domain;

namespace BAS.Infrastructure
{
    public sealed class ScenarioStorage : IScenarioRepository
    {
        public readonly string Root;
        readonly string demoDirectory;
        public static readonly HashSet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".py", ".bas" };
        public const string DemoFile = "demo/example.py";
        public ScenarioStorage(string root, string demoDirectory)
        { Root=Path.GetFullPath(root); this.demoDirectory=demoDirectory; }

        string DirectoryFor(string id)
        {
            if (!Guid.TryParseExact(id,"N",out var guid) || guid==Guid.Empty) throw new InvalidDataException("Некорректный ID сценария.");
            var path=Path.Combine(Root,guid.ToString("N"));
            CheckDirectory(Root); CheckDirectory(path);
            return path;
        }
        static void CheckDirectory(string path)
        {
            if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint)!=0)
                throw new IOException("Перенаправленный каталог сценария недопустим.");
        }
        public string Import(string id,string source)
        {
            if (string.IsNullOrWhiteSpace(source) || !File.Exists(source) || !Extensions.Contains(Path.GetExtension(source)))
                throw new InvalidDataException("Укажите существующий файл: "+string.Join(", ", Extensions));
            string directory=DirectoryFor(id);
            Directory.CreateDirectory(directory);
            string name=Guid.NewGuid().ToString("N")+Path.GetExtension(source).ToLowerInvariant();
            string target=Path.Combine(directory,name);
            using (var input=File.OpenRead(source))
            using (var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                input.CopyTo(output);
            }
            return name;
        }
        public bool Available(string id,string name)
        {
            if (!Guid.TryParseExact(id,"N",out _) || string.IsNullOrEmpty(name)) return false;
            if (name==DemoFile) return File.Exists(Path.Combine(demoDirectory,"example.py"));
            if (name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || !Extensions.Contains(Path.GetExtension(name)) ||
                !Guid.TryParseExact(Path.GetFileNameWithoutExtension(name),"N",out _)) return false;
            try
            {
                var path=Path.Combine(DirectoryFor(id),name);
                return File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        static readonly System.Text.UTF8Encoding Strict = new System.Text.UTF8Encoding(false,true);
        static string ReadText(string path)
        {
            using var input = File.OpenRead(path);
            if (input.Length > BasParser.MaxBytes) throw new InvalidDataException("Предел исходника 32 КиБ");
            var bytes = new byte[(int)input.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = input.Read(bytes,offset,bytes.Length-offset);
                if (count == 0) throw new InvalidDataException("Файл изменён");
                offset += count;
            }
            return Strict.GetString(bytes).TrimStart('\uFEFF');
        }

        public string Example(bool counter = false) =>
            ReadText(Path.Combine(demoDirectory,counter ? "counter.bas" : "diagnostics.bas"));

        public string Source(string id, string name)
        {
            if (!Available(id,name)) throw new InvalidDataException("Нет разрешённого исходника");
            return ReadText(name == DemoFile ? Path.Combine(demoDirectory,"example.py") : Path.Combine(DirectoryFor(id),name));
        }

        public string SaveScript(string id, string text)
        {
            if (text == null || text.Length > BasParser.MaxBytes || Strict.GetByteCount(text) > BasParser.MaxBytes)
                throw new InvalidDataException("Предел исходника 32 КиБ");
            var directory = DirectoryFor(id);
            Directory.CreateDirectory(directory);
            var name = Guid.NewGuid().ToString("N") + ".bas";
            using var stream = new FileStream(Path.Combine(directory,name),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            var bytes = Strict.GetBytes(text);
            stream.Write(bytes,0,bytes.Length);
            stream.Flush(true);
            return name;
        }

        public IEnumerable<string> SavedIds()
        {
            if (!Directory.Exists(Root)) return Array.Empty<string>();
            return Directory.GetDirectories(Root).Select(Path.GetFileName)
                .Where(id=>Guid.TryParseExact(id,"N",out _) && File.Exists(Path.Combine(DirectoryFor(id),"scenario.json"))).OrderBy(id=>id).ToArray();
        }
        public void Save(Scenario scenario)
        {
            string directory=DirectoryFor(scenario.id);
            Directory.CreateDirectory(directory);
            string dest=Path.Combine(directory,"scenario.json");
            string temp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using (var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    new DataContractJsonSerializer(typeof(Scenario)).WriteObject(stream,scenario);
                    stream.Flush(true);
                }
                if (File.Exists(dest)) File.Replace(temp,dest,null);
                else File.Move(temp,dest);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        public Scenario Load(string id)
        {
            var path=Path.Combine(DirectoryFor(id),"scenario.json");
            using (var stream=File.OpenRead(path))
            {
                Scenario s;
                try { s=(Scenario)new DataContractJsonSerializer(typeof(Scenario)).ReadObject(stream); }
                catch (System.Runtime.Serialization.SerializationException ex) { throw new InvalidDataException("Повреждён JSON сценария.",ex); }
                if (s==null || s.formatVersion!=1 || s.id!=id || s.environment==null || s.criteria==null || s.route==null ||
                    s.drones==null || s.drones.Any(d=>d==null || d.algorithm==null || d.sensors==null || d.sensors.Contains(null)) || s.route.Contains(null))
                    throw new InvalidDataException("Неподдерживаемая версия или нарушена структура сценария.");
                return s;
            }
        }
    }
}
