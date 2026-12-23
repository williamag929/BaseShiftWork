using System;
using System.Linq;
using System.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// A member's scope is kept for a short while. Anything that changes who may do what makes every kept one stale at
    /// once on this server, so taking access away acts on the next request; another server, and who has shifts where,
    /// catch up within <see cref="Kept"/>.
    /// </summary>
    public static class SiteScopeCache
    {
        public static readonly TimeSpan Kept = TimeSpan.FromSeconds(30);

        private static long _version;

        public static long Version => Interlocked.Read(ref _version);

        public static void Changed() => Interlocked.Increment(ref _version);

        public static bool Touches(ChangeTracker changes) => changes.Entries().Any(e =>
            e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                ? e.Entity is UserRole or RolePermission or Role or Permission or CompanyUser or CompanyUserProfile or UserLocationScope
                    || (e.State == EntityState.Deleted && e.Entity is Location or Person)
                : false);
    }
}
