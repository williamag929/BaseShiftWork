using System;
using System.ComponentModel.DataAnnotations;

namespace ShiftWork.Api.Models
{
    /// <summary>
    /// A stored file that has to be removed. It is written in the same transaction that forgets the file, so a
    /// storage that fails or a restart can't leave it behind.
    /// </summary>
    public class PendingFileDeletion
    {
        public long PendingFileDeletionId { get; set; }
        [MaxLength(100)]
        public string Bucket { get; set; } = string.Empty;
        [MaxLength(1024)]
        public string Key { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime NextAttemptAt { get; set; }
        public int Attempts { get; set; }
    }
}
