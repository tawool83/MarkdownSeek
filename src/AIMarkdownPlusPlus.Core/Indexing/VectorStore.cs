using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AIMarkdownPlusPlus.Core.Indexing
{
    /// <summary>
    /// 조각 열쇠 → 벡터. vectors.bin에 덧붙이기만 한다. Design Ref: workspace-search §5.2
    ///
    /// 형식: 머리 "AIMV" + 판(int32) + 차원(int32), 기록 [열쇠 16바이트][float32 × 차원].
    /// 벡터는 길이 1로 맞춰 저장하므로 내적이 곧 코사인 유사도다.
    /// 중간에 꺼져 꼬리가 잘렸으면 그 기록은 버리고 다음 덧붙이기 전에 잘라 낸다.
    /// 모든 멤버는 여러 스레드에서 불러도 된다.
    /// </summary>
    public sealed class VectorStore
    {
        public const string FileName = "vectors.bin";
        private const int Version = 1;
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("AIMV");
        private const int HeaderLength = 12;

        private readonly object _lock = new object();
        private readonly string _path;
        private readonly Dictionary<string, float[]> _vectors = new Dictionary<string, float[]>(StringComparer.Ordinal);
        private long _validLength;

        private VectorStore(string path)
        {
            _path = path;
        }

        /// <summary>차원 수. 아직 하나도 없으면 0.</summary>
        public int Dimensions { get; private set; }

        public int Count
        {
            get { lock (_lock) return _vectors.Count; }
        }

        /// <summary>파일에 있는 기록 수(같은 열쇠가 두 번 들어간 것, 이제 쓰지 않는 것 포함).</summary>
        public int StoredRecords { get; private set; }

        /// <summary>파일을 읽는다. 없으면 빈 저장소. 머리가 맞지 않으면 InvalidDataException.</summary>
        public static VectorStore Open(string path)
        {
            var store = new VectorStore(path);
            if (!File.Exists(path)) return store;

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(stream))
            {
                if (stream.Length < HeaderLength) return store;   // 머리를 쓰다 꺼졌다
                byte[] magic = reader.ReadBytes(4);
                int version = reader.ReadInt32();
                int dims = reader.ReadInt32();
                if (!Same(magic, Magic) || version != Version || dims <= 0 || dims > 65536)
                {
                    throw new InvalidDataException("Not a vector file.");
                }

                store.Dimensions = dims;
                int recordLength = ChunkKey.ByteLength + dims * 4;
                long records = (stream.Length - HeaderLength) / recordLength;
                byte[] buffer = new byte[recordLength];
                for (long r = 0; r < records; r++)
                {
                    if (stream.Read(buffer, 0, recordLength) != recordLength) break;
                    string key = ChunkKey.ToHex(buffer, ChunkKey.ByteLength);
                    var vector = new float[dims];
                    Buffer.BlockCopy(buffer, ChunkKey.ByteLength, vector, 0, dims * 4);
                    store._vectors[key] = vector;
                    store.StoredRecords++;
                }
                store._validLength = HeaderLength + records * recordLength;
            }
            return store;
        }

        public bool Contains(string key)
        {
            lock (_lock) return _vectors.ContainsKey(key);
        }

        public bool TryGet(string key, out float[] vector)
        {
            lock (_lock) return _vectors.TryGetValue(key, out vector);
        }

        /// <summary>벡터를 덧붙이고 디스크에 내린다. 이미 있는 열쇠는 건너뛴다. 차원이 다르면 ArgumentException.</summary>
        public void Append(IReadOnlyList<KeyValuePair<string, float[]>> items)
        {
            if (items == null || items.Count == 0) return;

            lock (_lock)
            {
                if (Dimensions == 0) Dimensions = items[0].Value.Length;
                foreach (KeyValuePair<string, float[]> item in items)
                {
                    if (item.Value == null || item.Value.Length != Dimensions)
                    {
                        throw new ArgumentException("The vector has " + (item.Value == null ? 0 : item.Value.Length) +
                                                    " dimensions, the index has " + Dimensions + ".");
                    }
                }

                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                using (var stream = new FileStream(_path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read))
                {
                    if (stream.Length < HeaderLength)
                    {
                        stream.SetLength(0);
                        WriteHeader(stream, Dimensions);
                        _validLength = HeaderLength;
                    }
                    else if (stream.Length != _validLength && _validLength >= HeaderLength)
                    {
                        // 잘린 꼬리를 버린다.
                        stream.SetLength(_validLength);
                    }
                    stream.Seek(0, SeekOrigin.End);

                    int recordLength = ChunkKey.ByteLength + Dimensions * 4;
                    byte[] buffer = new byte[recordLength];
                    foreach (KeyValuePair<string, float[]> item in items)
                    {
                        if (_vectors.ContainsKey(item.Key)) continue;
                        float[] unit = Normalize(item.Value);
                        Buffer.BlockCopy(ChunkKey.FromHex(item.Key), 0, buffer, 0, ChunkKey.ByteLength);
                        Buffer.BlockCopy(unit, 0, buffer, ChunkKey.ByteLength, Dimensions * 4);
                        stream.Write(buffer, 0, recordLength);
                        _vectors[item.Key] = unit;
                        StoredRecords++;
                    }
                    stream.Flush(true);
                    _validLength = stream.Length;
                }
            }
        }

        /// <summary>
        /// 남길 열쇠만으로 파일을 새로 쓴다. 쓸모없는 기록이 많을 때 색인이 쉬는 동안 부른다. 지운 수를 돌려준다.
        /// </summary>
        public int Compact(ISet<string> keep)
        {
            lock (_lock)
            {
                var drop = new List<string>();
                foreach (string key in _vectors.Keys) if (!keep.Contains(key)) drop.Add(key);
                if (Dimensions == 0) return 0;

                string temp = _path + ".tmp";
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    WriteHeader(stream, Dimensions);
                    int recordLength = ChunkKey.ByteLength + Dimensions * 4;
                    byte[] buffer = new byte[recordLength];
                    foreach (KeyValuePair<string, float[]> item in _vectors)
                    {
                        if (!keep.Contains(item.Key)) continue;
                        Buffer.BlockCopy(ChunkKey.FromHex(item.Key), 0, buffer, 0, ChunkKey.ByteLength);
                        Buffer.BlockCopy(item.Value, 0, buffer, ChunkKey.ByteLength, Dimensions * 4);
                        stream.Write(buffer, 0, recordLength);
                    }
                    stream.Flush(true);
                }
                Replace(temp, _path);

                foreach (string key in drop) _vectors.Remove(key);
                StoredRecords = _vectors.Count;
                _validLength = HeaderLength + (long)_vectors.Count * (ChunkKey.ByteLength + Dimensions * 4);
                return drop.Count;
            }
        }

        /// <summary>질문 벡터와 내적이 큰 열쇠 상위 count개. 질문 벡터도 길이 1로 맞춘다.</summary>
        public List<KeyValuePair<string, float>> Nearest(float[] query, int count, ISet<string> only = null)
        {
            var best = new List<KeyValuePair<string, float>>();
            if (query == null || count <= 0) return best;

            float[] unit = Normalize(query);
            lock (_lock)
            {
                if (unit.Length != Dimensions) return best;
                foreach (KeyValuePair<string, float[]> item in _vectors)
                {
                    if (only != null && !only.Contains(item.Key)) continue;
                    float[] vector = item.Value;
                    float dot = 0;
                    for (int i = 0; i < vector.Length; i++) dot += vector[i] * unit[i];

                    if (best.Count < count)
                    {
                        best.Add(new KeyValuePair<string, float>(item.Key, dot));
                        if (best.Count == count) best.Sort((a, b) => b.Value.CompareTo(a.Value));
                    }
                    else if (dot > best[count - 1].Value)
                    {
                        // 자리를 찾아 넣는다(count가 작아 선형으로 충분하다).
                        int at = count - 1;
                        while (at > 0 && best[at - 1].Value < dot) at--;
                        best.Insert(at, new KeyValuePair<string, float>(item.Key, dot));
                        best.RemoveAt(count);
                    }
                }
            }
            best.Sort((a, b) => b.Value.CompareTo(a.Value));
            return best;
        }

        public static float[] Normalize(float[] vector)
        {
            double sum = 0;
            foreach (float value in vector) sum += value * (double)value;
            var result = new float[vector.Length];
            if (sum <= 0) return result;
            float scale = (float)(1.0 / Math.Sqrt(sum));
            for (int i = 0; i < vector.Length; i++) result[i] = vector[i] * scale;
            return result;
        }

        internal static void Replace(string temp, string path)
        {
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        private static void WriteHeader(Stream stream, int dims)
        {
            var writer = new BinaryWriter(stream);
            writer.Write(Magic);
            writer.Write(Version);
            writer.Write(dims);
            writer.Flush();
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
