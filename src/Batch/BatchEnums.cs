namespace SourceGit.Batch
{
    /// <summary>
    /// What the batch operation aims at.
    /// </summary>
    public enum BatchTarget
    {
        Latest,
        SpecifiedRevision,
    }

    /// <summary>
    /// The 8-operation matrix: target(2) x lock(2) x recursive(2).
    /// </summary>
    public enum BatchOperation
    {
        UpdateLatest = 1,
        UpdateLatestAndLock = 2,
        UpdateLatestRecursive = 3,
        UpdateLatestAndLockRecursive = 4,
        CheckoutRevision = 5,
        CheckoutRevisionAndLock = 6,
        CheckoutRevisionRecursive = 7,
        CheckoutRevisionAndLockRecursive = 8,
    }

    public enum BatchCheckoutMode
    {
        /// <summary>Materialise submodule working trees.</summary>
        Checkout,

        /// <summary>Only rewrite the gitlink in the parent index; never clone.</summary>
        NoCheckout,
    }

    /// <summary>How a revision is assigned to submodules.</summary>
    public enum BatchVersionMode
    {
        /// <summary>One revision per .gitmodules name, applied to every repository containing it.</summary>
        ByName,

        /// <summary>Each (repository, submodule) pair gets its own revision.</summary>
        PerItem,
    }

    public enum BatchNameMatch
    {
        Exact,
        IgnoreCase,
        Contains,
        Regex,
    }

    public enum BatchItemKind
    {
        ParentRepository,
        Submodule,
    }

    public enum BatchItemStatus
    {
        /// <summary>Will be changed.</summary>
        Ready,

        /// <summary>Target equals current; nothing to do.</summary>
        NoChange,

        /// <summary>The revision could not be resolved on that remote.</summary>
        Unresolved,

        /// <summary>Pre-check refused it (dirty tree, no upstream, ...).</summary>
        Skipped,
    }

    public enum BatchItemAction
    {
        None,
        FastForward,
        Fetch,
        Checkout,
        Update,
    }

    /// <summary>
    /// Builds one of the 8 operations from the three independent toggles the wizard
    /// exposes: target, lock and recursion.
    /// </summary>
    public static class BatchOperationFactory
    {
        public static BatchOperation From(bool specifiedRevision, bool applyLock, bool recursive)
        {
            if (specifiedRevision)
            {
                if (recursive)
                    return applyLock ? BatchOperation.CheckoutRevisionAndLockRecursive : BatchOperation.CheckoutRevisionRecursive;

                return applyLock ? BatchOperation.CheckoutRevisionAndLock : BatchOperation.CheckoutRevision;
            }

            if (recursive)
                return applyLock ? BatchOperation.UpdateLatestAndLockRecursive : BatchOperation.UpdateLatestRecursive;

            return applyLock ? BatchOperation.UpdateLatestAndLock : BatchOperation.UpdateLatest;
        }
    }

    public static class BatchOperationExtensions
    {
        public static BatchTarget Target(this BatchOperation op)
        {
            return op switch
            {
                BatchOperation.CheckoutRevision or
                BatchOperation.CheckoutRevisionAndLock or
                BatchOperation.CheckoutRevisionRecursive or
                BatchOperation.CheckoutRevisionAndLockRecursive => BatchTarget.SpecifiedRevision,
                _ => BatchTarget.Latest,
            };
        }

        public static bool IsLock(this BatchOperation op)
        {
            return op switch
            {
                BatchOperation.UpdateLatestAndLock or
                BatchOperation.UpdateLatestAndLockRecursive or
                BatchOperation.CheckoutRevisionAndLock or
                BatchOperation.CheckoutRevisionAndLockRecursive => true,
                _ => false,
            };
        }

        public static bool IsRecursive(this BatchOperation op)
        {
            return op switch
            {
                BatchOperation.UpdateLatestRecursive or
                BatchOperation.UpdateLatestAndLockRecursive or
                BatchOperation.CheckoutRevisionRecursive or
                BatchOperation.CheckoutRevisionAndLockRecursive => true,
                _ => false,
            };
        }

        public static string DisplayName(this BatchOperation op)
        {
            var target = op.Target() == BatchTarget.Latest ? "更新到最新" : "到指定版本";
            var lockPart = op.IsLock() ? " + 锁定" : string.Empty;
            var recursivePart = op.IsRecursive() ? "（递归）" : string.Empty;
            return $"{target}{lockPart}{recursivePart}";
        }
    }
}
