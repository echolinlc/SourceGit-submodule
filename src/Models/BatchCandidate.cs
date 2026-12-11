using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SourceGit.Models
{
    public sealed class BatchCandidateItem
    {
        public bool IsParent { get; set; }
        public string RepoPath { get; set; } = string.Empty;
        public string RepoName { get; set; } = string.Empty;
        public string SubmoduleName { get; set; } = string.Empty;
        public string SubmodulePath { get; set; } = string.Empty;
        public string ParentChain { get; set; } = string.Empty;
        public string ContainerPath { get; set; } = string.Empty;
        public string TargetUrl { get; set; } = string.Empty;
        public int Depth { get; set; }
        public string CurrentSha { get; set; } = string.Empty;
        public string TargetSha { get; set; } = string.Empty;
        public string TargetRev { get; set; } = string.Empty;
        public string ActualSha { get; set; } = string.Empty;
        public string LockedSha { get; set; } = string.Empty;
        public string Tag { get; set; } = string.Empty;
    }

    public sealed class BatchCandidateBatch
    {
        public string Id { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public bool Recursive { get; set; }
        public bool ByNameMode { get; set; } = true;
        public bool Locked { get; set; }
        public string Status { get; set; } = "Prepared";
        public List<string> Repositories { get; set; } = [];
        public List<BatchCandidateItem> Items { get; set; } = [];

        public const string StatusPrepared = "Prepared";
        public const string StatusLocked = "Locked";
        public const string StatusStale = "Stale";
        public const string StatusPublished = "Published";

        public void MarkLocked()
        {
            Locked = true;
            Status = StatusLocked;
        }

        public void MarkStale()
        {
            Status = StatusStale;
        }

        public void MarkPublished()
        {
            Locked = true;
            Status = StatusPublished;
        }

        public List<string> Validate()
        {
            var problems = new List<string>();
            if (Items.Count == 0)
                problems.Add("批次没有任何候选项");

            foreach (var path in Repositories.Where(p => !Directory.Exists(p)))
                problems.Add($"仓库不存在：{path}");

            foreach (var item in Items.Where(i => !i.IsParent && string.IsNullOrEmpty(i.TargetSha)))
                problems.Add($"目标 SHA 缺失：{item.SubmodulePath}");

            return problems;
        }
    }

    public static class BatchCandidateStore
    {
        private static readonly object Gate = new();

        public static string StorageDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SourceGit", "BatchCandidates");

        public static List<BatchCandidateBatch> LoadAll()
        {
            lock (Gate)
            {
                var file = StorageFile;
                if (!File.Exists(file))
                    return [];

                var json = File.ReadAllText(file);
                return JsonSerializer.Deserialize(json, BatchCandidateJsonContext.Default.ListBatchCandidateBatch) ?? [];
            }
        }

        public static void Save(BatchCandidateBatch batch)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(StorageDir);
                var batches = LoadAll();
                var idx = batches.FindIndex(b => b.Id == batch.Id);
                if (idx >= 0)
                    batches[idx] = batch;
                else
                    batches.Add(batch);

                File.WriteAllText(StorageFile, JsonSerializer.Serialize(batches, BatchCandidateJsonContext.Default.ListBatchCandidateBatch));
            }
        }

        public static void Remove(string id)
        {
            lock (Gate)
            {
                var batches = LoadAll();
                batches.RemoveAll(b => b.Id == id);
                Directory.CreateDirectory(StorageDir);
                File.WriteAllText(StorageFile, JsonSerializer.Serialize(batches, BatchCandidateJsonContext.Default.ListBatchCandidateBatch));
            }
        }

        private static string StorageFile => Path.Combine(StorageDir, "candidates.json");
    }

    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(List<BatchCandidateBatch>))]
    internal partial class BatchCandidateJsonContext : JsonSerializerContext
    {
    }
}
