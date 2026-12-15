using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using AIMarkdownPlusPlus.Core.Workspace;

namespace AIMarkdownPlusPlus.Core.Indexing
{
    /// <summary>폴더와 색인 목록을 비교한 결과. Design Ref: workspace-search §5.3</summary>
    public sealed class IndexPlan
    {
        /// <summary>크기·시각이 같다. 할 일 없음.</summary>
        public int Unchanged { get; internal set; }

        /// <summary>시각만 바뀌었다(내용 해시가 같다). 시각만 고친다.</summary>
        public List<WorkspaceFile> Touched { get; } = new List<WorkspaceFile>();

        /// <summary>내용이 같은 파일이 사라진 경로에서 새 경로로 옮겨 갔다. 경로만 바꾼다.</summary>
        public List<KeyValuePair<string, WorkspaceFile>> Renamed { get; } = new List<KeyValuePair<string, WorkspaceFile>>();

        /// <summary>폴더에 없다(이름 변경으로 짝지어지지 않은 것). 목록에서 뺀다.</summary>
        public List<string> Removed { get; } = new List<string>();

        /// <summary>새로 생겼거나 내용이 바뀌었다. 나눠서 없는 조각만 임베딩한다.</summary>
        public List<WorkspaceFile> ToIndex { get; } = new List<WorkspaceFile>();

        /// <summary>크기 상한을 넘거나 전에 실패한 그대로여서 건너뛴다.</summary>
        public int Skipped { get; internal set; }

        /// <summary>읽고 해시를 계산한 파일 수.</summary>
        public int Hashed { get; internal set; }
    }

    /// <summary>
    /// 폴더의 지금 파일들과 색인 목록을 비교해 할 일을 정한다. Design Ref: workspace-search §5.3
    ///
    /// 크기와 시각이 같으면 읽지 않는다. 다를 때만 내용 해시를 계산한다. 이름 변경은 사라진 경로의 해시와
    /// 새 경로의 해시가 같으면 짝짓는다(감시가 이름 변경 이벤트를 놓쳤을 때의 대책). 짝지어도 임베딩하지 않는다.
    /// </summary>
    public static class IndexPlanner
    {
        /// <param name="hash">파일 내용의 SHA-256. 읽을 수 없으면 null.</param>
        public static IndexPlan Plan(
            IndexManifest manifest, IReadOnlyList<WorkspaceFile> files, Func<WorkspaceFile, string> hash,
            long maxBytes, CancellationToken cancellation)
        {
            var plan = new IndexPlan();
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var newcomers = new List<KeyValuePair<WorkspaceFile, string>>();

            foreach (WorkspaceFile file in files)
            {
                cancellation.ThrowIfCancellationRequested();
                present.Add(file.RelativePath);
                long modified = file.LastWriteUtc.Ticks;

                if (file.Size > maxBytes)
                {
                    plan.Skipped++;
                    continue;
                }

                FailedFile failed;
                if (manifest.Failed.TryGetValue(file.RelativePath, out failed) && failed.Size == file.Size && failed.Modified == modified)
                {
                    plan.Skipped++;
                    continue;
                }

                IndexedFile known;
                if (manifest.Files.TryGetValue(file.RelativePath, out known))
                {
                    if (known.Size == file.Size && known.Modified == modified)
                    {
                        plan.Unchanged++;
                        continue;
                    }

                    string sha = hash(file);
                    plan.Hashed++;
                    if (sha != null && string.Equals(sha, known.Sha256, StringComparison.Ordinal)) plan.Touched.Add(file);
                    else plan.ToIndex.Add(file);
                    continue;
                }

                newcomers.Add(new KeyValuePair<WorkspaceFile, string>(file, null));
            }

            // 사라진 경로: 해시 → 경로들.
            var missing = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var missingPaths = new List<string>();
            foreach (KeyValuePair<string, IndexedFile> item in manifest.Files)
            {
                if (present.Contains(item.Key)) continue;
                missingPaths.Add(item.Key);
                if (string.IsNullOrEmpty(item.Value.Sha256)) continue;
                List<string> paths;
                if (!missing.TryGetValue(item.Value.Sha256, out paths)) missing[item.Value.Sha256] = paths = new List<string>();
                paths.Add(item.Key);
            }

            var paired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<WorkspaceFile, string> newcomer in newcomers)
            {
                cancellation.ThrowIfCancellationRequested();
                WorkspaceFile file = newcomer.Key;
                List<string> candidates;
                string sha = missing.Count > 0 ? hash(file) : null;
                if (missing.Count > 0) plan.Hashed++;

                if (sha != null && missing.TryGetValue(sha, out candidates) && candidates.Count > 0)
                {
                    string old = candidates[0];
                    candidates.RemoveAt(0);
                    paired.Add(old);
                    plan.Renamed.Add(new KeyValuePair<string, WorkspaceFile>(old, file));
                }
                else
                {
                    plan.ToIndex.Add(file);
                }
            }

            plan.Removed.AddRange(missingPaths.Where(path => !paired.Contains(path)));

            // 목록에서 실패로 남은 것 중 폴더에 없는 것도 정리한다.
            foreach (string path in manifest.Failed.Keys)
            {
                if (!present.Contains(path) && !manifest.Files.ContainsKey(path)) plan.Removed.Add(path);
            }
            return plan;
        }

        /// <summary>
        /// 임베딩 없이 할 수 있는 것(시각 고치기, 이름 바꾸기, 빼기)을 목록에 반영한다.
        /// </summary>
        public static void ApplyWithoutEmbedding(IndexManifest manifest, IndexPlan plan)
        {
            foreach (WorkspaceFile file in plan.Touched)
            {
                IndexedFile known;
                if (!manifest.Files.TryGetValue(file.RelativePath, out known)) continue;
                manifest.Files[file.RelativePath] = new IndexedFile
                {
                    Size = file.Size,
                    Modified = file.LastWriteUtc.Ticks,
                    Sha256 = known.Sha256,
                    Chunks = known.Chunks,
                };
            }

            foreach (KeyValuePair<string, WorkspaceFile> rename in plan.Renamed)
            {
                IndexedFile known;
                if (!manifest.Files.TryGetValue(rename.Key, out known)) continue;
                manifest.Files.Remove(rename.Key);
                manifest.Files[rename.Value.RelativePath] = new IndexedFile
                {
                    Size = rename.Value.Size,
                    Modified = rename.Value.LastWriteUtc.Ticks,
                    Sha256 = known.Sha256,
                    Chunks = known.Chunks,
                };
            }

            foreach (string path in plan.Removed)
            {
                manifest.Files.Remove(path);
                manifest.Failed.Remove(path);
            }
        }
    }
}
