namespace SourceGit.Models
{
    public enum SubmoduleStatus
    {
        Normal = 0,
        NotInited,
        RevisionChanged,
        Unmerged,
        Modified,
    }

    public class Submodule
    {
        /// <summary>
        /// The `name` key from .gitmodules. Cross-repository batch matching works on
        /// this value, not on the path (paths differ between repositories).
        /// </summary>
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string SHA { get; set; } = string.Empty;
        public string URL { get; set; } = string.Empty;
        public string Branch { get; set; } = string.Empty;
        public SubmoduleStatus Status { get; set; } = SubmoduleStatus.Normal;
        public bool IsDirty => Status > SubmoduleStatus.NotInited;
    }
}
