using System;
using System.Collections.Generic;
using System.Linq;

namespace SourceGit.Batch
{
    /// <summary>The five phases the wizard reports as a single progress notification.</summary>
    public enum BatchPhase
    {
        PreparePlan = 1,
        Initialize = 2,
        Analyze = 3,
        Execute = 4,
        Verify = 5,
    }

    public sealed class BatchProgress
    {
        public BatchPhase Phase { get; set; } = BatchPhase.Execute;

        public string RepoPath { get; set; } = string.Empty;

        public string Detail { get; set; } = string.Empty;

        public int Completed { get; set; }

        public int Total { get; set; }

        public string PhaseName => Phase switch
        {
            BatchPhase.PreparePlan => "准备计划",
            BatchPhase.Initialize => "逐仓库初始化",
            BatchPhase.Analyze => "分析",
            BatchPhase.Execute => "执行",
            BatchPhase.Verify => "验证",
            _ => string.Empty,
        };
    }

    public enum BatchRepoStatus
    {
        Success,
        Failed,
        RolledBack,
        Skipped,
    }

    public sealed class BatchChange
    {
        public string ContainerPath { get; set; } = string.Empty;

        public string DisplayPath { get; set; } = string.Empty;

        public string OldSha { get; set; } = string.Empty;

        public string NewSha { get; set; } = string.Empty;
    }

    public sealed class BatchCommit
    {
        public string ContainerPath { get; set; } = string.Empty;

        public string Branch { get; set; } = string.Empty;

        public string Sha { get; set; } = string.Empty;

        public string Subject { get; set; } = string.Empty;
    }

    public sealed class BatchRepoResult
    {
        public string RepoPath { get; set; } = string.Empty;

        public string RepoName { get; set; } = string.Empty;

        public BatchRepoStatus Status { get; set; } = BatchRepoStatus.Skipped;

        public string Message { get; set; } = string.Empty;

        public List<BatchChange> Changes { get; set; } = [];

        public List<BatchCommit> Commits { get; set; } = [];

        /// <summary>Tags created on this repository (outermost repositories only).</summary>
        public List<string> Tags { get; set; } = [];

        public bool RolledBack { get; set; }
    }

    public sealed class BatchVerifyFailure
    {
        public string RepoPath { get; set; } = string.Empty;

        public string DisplayPath { get; set; } = string.Empty;

        public string Expected { get; set; } = string.Empty;

        public string Actual { get; set; } = string.Empty;
    }

    public sealed class BatchReport
    {
        public List<BatchRepoResult> Results { get; } = [];

        public List<BatchVerifyFailure> VerifyFailures { get; } = [];

        public int SuccessCount { get; private set; }

        public int FailedCount { get; private set; }

        public int SkippedCount { get; private set; }

        public int RolledBackCount { get; private set; }

        public int VerifiedItems { get; private set; }

        public int ExpectedItems { get; private set; }

        public void SetVerify(int verified, int expected)
        {
            VerifiedItems = verified;
            ExpectedItems = expected;
        }

        public bool HasCommits => Results.Any(r => r.Commits.Count > 0);

        /// <summary>Commits awaiting a human-initiated push.</summary>
        public IEnumerable<BatchCommit> PendingPush => Results
            .Where(r => r.Status == BatchRepoStatus.Success)
            .SelectMany(r => r.Commits);

        public void Summarize()
        {
            SuccessCount = Results.Count(r => r.Status == BatchRepoStatus.Success);
            FailedCount = Results.Count(r => r.Status == BatchRepoStatus.Failed);
            SkippedCount = Results.Count(r => r.Status == BatchRepoStatus.Skipped);
            RolledBackCount = Results.Count(r => r.Status == BatchRepoStatus.RolledBack || r.RolledBack);
        }

        public string Summary()
        {
            return $"成功 {SuccessCount} 仓库 · 失败 {FailedCount} · 跳过 {SkippedCount} · " +
                   $"已回滚 {RolledBackCount} · 验证 {VerifiedItems}/{ExpectedItems} 一致";
        }
    }
}
