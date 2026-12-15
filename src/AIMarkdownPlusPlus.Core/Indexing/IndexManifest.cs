using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace AIMarkdownPlusPlus.Core.Indexing
{
    /// <summary>색인한 조각 하나. 본문은 저장하지 않는다(발췌는 그때 파일에서 읽는다).</summary>
    public sealed class IndexedChunk
    {
        public string Key { get; set; }

        /// <summary>1부터.</summary>
        public int Start { get; set; }

        /// <summary>1부터, 포함.</summary>
        public int End { get; set; }

        public string Heading { get; set; }
    }

    /// <summary>색인한 파일 하나.</summary>
    public sealed class IndexedFile
    {
        public long Size { get; set; }

        /// <summary>마지막 수정 시각(UTC)의 Ticks.</summary>
        public long Modified { get; set; }

        /// <summary>파일 내용의 SHA-256. 이름 변경을 짝지을 때 쓴다.</summary>
        public string Sha256 { get; set; }

        public List<IndexedChunk> Chunks { get; set; } = new List<IndexedChunk>();
    }

    /// <summary>색인하지 못한 파일. 크기나 시각이 바뀌면 다시 해 본다.</summary>
    public sealed class FailedFile
    {
        public string Reason { get; set; }

        public long Size { get; set; }

        public long Modified { get; set; }
    }

    /// <summary>
    /// 색인 목록(manifest.json): 상대 경로 → 파일 정보와 조각들. Design Ref: workspace-search §5.2
    ///
    /// 경로는 작업 폴더 기준, 구분자 "/", 대소문자를 가리지 않는다.
    /// 저장은 임시 파일에 쓰고 바꾼다. 벡터를 먼저 덧붙이고 목록을 나중에 쓰므로 목록이 가리키는 벡터는 항상 있다.
    /// 여러 스레드에서 쓰지 않는다(색인 일꾼 하나가 주인이다). 검색은 Snapshot으로 읽는다.
    /// </summary>
    public sealed class IndexManifest
    {
        public const string FileName = "manifest.json";
        public const int CurrentVersion = 1;

        public int Version { get; set; } = CurrentVersion;

        public string Root { get; set; }

        public string Model { get; set; }

        public int Dims { get; set; }

        public Dictionary<string, IndexedFile> Files { get; set; } = NewMap<IndexedFile>();

        public Dictionary<string, FailedFile> Failed { get; set; } = NewMap<FailedFile>();

        /// <summary>조각 수(같은 열쇠도 따로 센다).</summary>
        [JsonIgnore]
        public int ChunkCount => Files.Values.Sum(file => file.Chunks.Count);

        /// <summary>목록이 가리키는 열쇠 전부.</summary>
        public HashSet<string> Keys()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (IndexedFile file in Files.Values) foreach (IndexedChunk chunk in file.Chunks) keys.Add(chunk.Key);
            return keys;
        }

        /// <summary>
        /// 파일을 읽는다. 없으면 null. 깨졌으면 null을 돌려주고 깨진 파일은 .bak으로 옮긴다(처음부터 다시 색인한다).
        /// </summary>
        public static IndexManifest Load(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                IndexManifest manifest = JsonConvert.DeserializeObject<IndexManifest>(File.ReadAllText(path, Encoding.UTF8));
                if (manifest == null || manifest.Version != CurrentVersion) return null;
                manifest.Files = CopyMap(manifest.Files);
                manifest.Failed = CopyMap(manifest.Failed);
                foreach (IndexedFile file in manifest.Files.Values)
                {
                    if (file.Chunks == null) file.Chunks = new List<IndexedChunk>();
                }
                return manifest;
            }
            catch (JsonException)
            {
                try { File.Copy(path, path + ".bak", true); } catch (IOException) { }
                return null;
            }
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(this, Formatting.None), new UTF8Encoding(false));
            VectorStore.Replace(temp, path);
        }

        /// <summary>
        /// 파일 이름이 바뀌었다(이동 포함). 폴더면 그 아래를 모두 옮긴다. 옮긴 파일 수를 돌려준다.
        /// 임베딩도 파일 읽기도 하지 않는다. Design Ref: workspace-search §5.3
        /// </summary>
        public int Rename(string oldPath, string newPath)
        {
            oldPath = Clean(oldPath);
            newPath = Clean(newPath);
            if (oldPath.Length == 0 || newPath.Length == 0 || string.Equals(oldPath, newPath, StringComparison.Ordinal)) return 0;

            int moved = 0;
            IndexedFile file;
            if (Files.TryGetValue(oldPath, out file))
            {
                Files.Remove(oldPath);
                Files[newPath] = file;
                moved++;
            }
            FailedFile failed;
            if (Failed.TryGetValue(oldPath, out failed))
            {
                Failed.Remove(oldPath);
                Failed[newPath] = failed;
            }

            string prefix = oldPath + "/";
            foreach (string path in Files.Keys.Where(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                IndexedFile child = Files[path];
                Files.Remove(path);
                Files[newPath + "/" + path.Substring(prefix.Length)] = child;
                moved++;
            }
            foreach (string path in Failed.Keys.Where(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                FailedFile child = Failed[path];
                Failed.Remove(path);
                Failed[newPath + "/" + path.Substring(prefix.Length)] = child;
            }
            return moved;
        }

        /// <summary>파일이나 폴더를 목록에서 뺀다. 뺀 파일 수.</summary>
        public int Remove(string path)
        {
            path = Clean(path);
            int removed = Files.Remove(path) ? 1 : 0;
            Failed.Remove(path);
            string prefix = path + "/";
            foreach (string child in Files.Keys.Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                Files.Remove(child);
                removed++;
            }
            foreach (string child in Failed.Keys.Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                Failed.Remove(child);
            }
            return removed;
        }

        /// <summary>검색이 읽을 사본. 색인 일꾼이 원본을 고쳐도 검색에 영향이 없다.</summary>
        public IndexManifest Snapshot()
        {
            var copy = new IndexManifest { Version = Version, Root = Root, Model = Model, Dims = Dims };
            foreach (KeyValuePair<string, IndexedFile> item in Files) copy.Files[item.Key] = item.Value;
            foreach (KeyValuePair<string, FailedFile> item in Failed) copy.Failed[item.Key] = item.Value;
            return copy;
        }

        public static string Clean(string path)
        {
            return (path ?? "").Replace('\\', '/').Trim('/');
        }

        private static Dictionary<string, T> NewMap<T>()
        {
            return new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        }

        private static Dictionary<string, T> CopyMap<T>(Dictionary<string, T> source)
        {
            Dictionary<string, T> map = NewMap<T>();
            if (source != null) foreach (KeyValuePair<string, T> item in source) map[Clean(item.Key)] = item.Value;
            return map;
        }
    }
}
