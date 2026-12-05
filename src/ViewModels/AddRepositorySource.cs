using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

using SourceGit.Batch;

namespace SourceGit.ViewModels
{
    /// <summary>One repository offered while adding a source.</summary>
    public class SourceEntryOption : ObservableObject
    {
        public string Name { get; init; } = string.Empty;

        public string Detail { get; init; } = string.Empty;

        public string LocalPath { get; init; } = string.Empty;

        public string RemoteUrl { get; init; } = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public string Display => string.IsNullOrEmpty(Detail) ? Name : $"{Name}   ·   {Detail}";

        private bool _isSelected = true;
    }
}
