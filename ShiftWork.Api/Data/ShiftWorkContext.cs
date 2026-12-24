using ShiftWork.Api.Services;
using System;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Models;

// ... other using statements
namespace ShiftWork.Api.Data
{
    public class ShiftWorkContext : IdentityUserContext<Account, Guid>
    {
        public ShiftWorkContext(DbContextOptions<ShiftWorkContext> options) : base(options)
        {
        }

        public DbSet<AccountSession> AccountSessions { get; set; }
        public DbSet<AccountSessionToken> AccountSessionTokens { get; set; }
        public DbSet<AccountToken> AccountTokens { get; set; }
        public DbSet<Invitation> Invitations { get; set; }
        public DbSet<SignInEvent> SignInEvents { get; set; }

        public DbSet<Area> Areas { get; set; }
        public DbSet<CostCode> CostCodes { get; set; }
        public DbSet<ProcoreConnection> ProcoreConnections { get; set; }
        public DbSet<Company> Companies { get; set; }
        public DbSet<Location> Locations { get; set; }
        public DbSet<Person> Persons { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<Schedule> Schedules { get; set; }
        public DbSet<ScheduleShift> ScheduleShifts { get; set; }
        public DbSet<TaskShift> TaskShifts { get; set; }
        public DbSet<Crew> Crews { get; set; }
        public DbSet<PersonCrew> PersonCrews { get; set; }

        public DbSet<CompanyUser> CompanyUsers { get; set; }
        public DbSet<CompanyUserProfile> CompanyUserProfiles { get; set; }
        public DbSet<ShiftEvent> ShiftEvents { get; set; }
        public DbSet<KioskQuestion> KioskQuestions { get; set; }
        public DbSet<KioskAnswer> KioskAnswers { get; set; }
        public DbSet<KioskDevice> KioskDevices { get; set; }
        public DbSet<KioskRefusedPunch> KioskRefusedPunches { get; set; }
        public DbSet<KioskPinKey> KioskPinKeys { get; set; }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            StampPinRules();
            StampReturns();
            ErasedPeople.ForgetAsync(this, sync: true).GetAwaiter().GetResult();
            var access = SiteScopeCache.Touches(ChangeTracker);
            var written = base.SaveChanges(acceptAllChangesOnSuccess);
            if (access) SiteScopeCache.Changed();
            return written;
        }

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            StampPinRules();
            StampReturns();
            await ErasedPeople.ForgetAsync(this, sync: false, cancellationToken);
            var access = SiteScopeCache.Touches(ChangeTracker);
            var written = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            if (access) SiteScopeCache.Changed();
            return written;
        }

        private void StampReturns()
        {
            foreach (var person in ChangeTracker.Entries<Person>().Where(e => e.State == EntityState.Modified && e.Entity.ErasedAt != null))
                if (person.Property(p => p.Status).OriginalValue == "Inactive" && person.Entity.Status != "Inactive")
                    person.Entity.ReturnedAt ??= DateTime.UtcNow;
        }

        // Saved here, whoever changes them, because a tablet punch is judged by the rules at its tap.
        private void StampPinRules()
        {
            foreach (var person in ChangeTracker.Entries<Person>().Where(e => e.State == EntityState.Modified))
                if (person.Property(p => p.Pin).OriginalValue != person.Entity.Pin) person.Entity.PinChangedAt = DateTime.UtcNow;
            foreach (var site in ChangeTracker.Entries<Location>().Where(e => e.State == EntityState.Modified))
                if (!site.Property(l => l.RequirePin).OriginalValue && site.Entity.RequirePin) site.Entity.RequirePinSince = DateTime.UtcNow;
        }
        public DbSet<ReplacementRequest> ReplacementRequests { get; set; }
        public DbSet<ShiftOffer> ShiftOffers { get; set; }
        public DbSet<TimeOffRequest> TimeOffRequests { get; set; }
        public DbSet<PTOLedger> PTOLedgers { get; set; }
        public DbSet<CompanySettings> CompanySettings { get; set; }
        public DbSet<BreakRuleVersion> BreakRuleVersions { get; set; }
        public DbSet<DeviceToken> DeviceTokens { get; set; }
        public DbSet<ShiftSummaryApproval> ShiftSummaryApprovals { get; set; }
        public DbSet<ClockReminder> ClockReminders { get; set; }
        public DbSet<PunchCorrection> PunchCorrections { get; set; }
        public DbSet<AuditHistory> AuditHistories { get; set; }
        public DbSet<Permission> Permissions { get; set; }
        public DbSet<RolePermission> RolePermissions { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }
        public DbSet<UserLocationScope> UserLocationScopes { get; set; }

        // v2 Content & Communication
        public DbSet<Bulletin> Bulletins { get; set; }
        public DbSet<BulletinRead> BulletinReads { get; set; }
        public DbSet<LocationDailyReport> LocationDailyReports { get; set; }
        public DbSet<ReportMedia> ReportMedia { get; set; }
        public DbSet<Document> Documents { get; set; }
        public DbSet<DocumentReadLog> DocumentReadLogs { get; set; }
        public DbSet<SafetyContent> SafetyContents { get; set; }
        public DbSet<SafetyAcknowledgment> SafetyAcknowledgments { get; set; }
        public DbSet<Credential> Credentials { get; set; }
        public DbSet<StripeProcessedEvent> StripeProcessedEvents { get; set; }
        public DbSet<ErrorReport> ErrorReports { get; set; }
        public DbSet<PendingFileDeletion> PendingFileDeletions { get; set; }
        public DbSet<PendingDepartureNotice> PendingDepartureNotices { get; set; }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<string>().UseCollation(LoqzenDatabase.IgnoreCase);
            configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            // The database gives the ids. A client that sends one is refused, instead of taking an id another company will need.
            modelBuilder.UseIdentityAlwaysColumns();
            modelBuilder.HasCollation(LoqzenDatabase.IgnoreCase, locale: "und-u-ks-level2", provider: "icu", deterministic: false);
            AccountModelConfiguration.Apply(modelBuilder);

            modelBuilder.Entity<ShiftEvent>().ToTable("ShiftEvents");
            modelBuilder.Entity<Company>().ToTable("Companies");
            modelBuilder.Entity<Company>()
                .HasIndex(c => c.StripeCustomerId)
                .IsUnique()
                .HasFilter("\"StripeCustomerId\" IS NOT NULL");

            modelBuilder.Entity<StripeProcessedEvent>(e =>
            {
                e.ToTable("StripeProcessedEvents");
                e.HasKey(x => x.EventId);
                e.Property(x => x.EventId).HasMaxLength(255);
                e.Property(x => x.Type).HasMaxLength(100);
            });
            modelBuilder.Entity<Person>().ToTable("People");
            modelBuilder.Entity<Area>().ToTable("Areas");
            modelBuilder.Entity<CostCode>().ToTable("CostCodes");
            modelBuilder.Entity<ProcoreConnection>().ToTable("ProcoreConnections");
            modelBuilder.Entity<ProcoreConnection>().HasIndex(p => p.CompanyId).IsUnique();
            modelBuilder.Entity<Location>().ToTable("Locations");
            modelBuilder.Entity<Location>().Property(l => l.NfcTagKey).HasMaxLength(64);
            modelBuilder.Entity<Location>().HasIndex(l => l.NfcTagKey).IsUnique();
            modelBuilder.Entity<Role>().ToTable("Roles");
            modelBuilder.Entity<Schedule>().ToTable("Schedules");
            modelBuilder.Entity<ScheduleShift>().ToTable("ScheduleShifts");
            // The sentinel keeps an explicit 0 ("take nothing off") from being replaced by the database default.
            modelBuilder.Entity<CompanySettings>().Property(s => s.AutoDeductBreakMinutes).HasDefaultValue(30).HasSentinel(30);
            modelBuilder.Entity<BreakRuleVersion>().HasIndex(v => new { v.CompanyId, v.EffectiveFrom }).IsUnique();
            modelBuilder.Entity<BreakRuleVersion>().Property(v => v.MinHours).HasColumnType("numeric(4,2)");
            modelBuilder.Entity<CompanySettings>().Property(s => s.ClockReminderMinutes).HasDefaultValue(10).HasSentinel(10);
            modelBuilder.Entity<TaskShift>().ToTable("TaskShifts");
            modelBuilder.Entity<Crew>().ToTable("Crews");
            modelBuilder.Entity<CompanyUser>().ToTable("CompanyUsers");
            modelBuilder.Entity<KioskQuestion>().ToTable("KioskQuestions");
            modelBuilder.Entity<KioskAnswer>().ToTable("KioskAnswers");
            modelBuilder.Entity<KioskAnswer>().HasIndex(a => a.ShiftEventId);
            modelBuilder.Entity<KioskDevice>(e =>
            {
                e.ToTable("KioskDevices");
                e.HasIndex(d => d.KeyHash).IsUnique();
                e.HasIndex(d => d.CodeHash).IsUnique();
                e.HasIndex(d => d.CompanyId);
                e.HasOne<Company>().WithMany().HasForeignKey(d => d.CompanyId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<KioskRefusedPunch>(e =>
            {
                e.ToTable("KioskRefusedPunches");
                e.HasIndex(r => new { r.CompanyId, r.EventLogId }).IsUnique();
                e.HasIndex(r => new { r.CompanyId, r.PersonId, r.RecordedAt });
                e.HasOne<Company>().WithMany().HasForeignKey(r => r.CompanyId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<KioskPinKey>(e =>
            {
                e.ToTable("KioskPinKeys");
                e.HasOne<Company>().WithMany().HasForeignKey(k => k.CompanyId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<AuditHistory>().ToTable("AuditHistories");
            modelBuilder.Entity<Permission>().ToTable("Permissions");
            modelBuilder.Entity<RolePermission>().ToTable("RolePermissions");
            modelBuilder.Entity<UserRole>().ToTable("UserRoles");
            modelBuilder.Entity<CompanyUserProfile>().ToTable("CompanyUserProfiles");
            modelBuilder.Entity<Credential>().ToTable("Credentials");

            modelBuilder.Entity<RolePermission>()
                .HasKey(rp => new { rp.RoleId, rp.PermissionId });

            modelBuilder.Entity<RolePermission>()
                .HasOne(rp => rp.Role)
                .WithMany()
                .HasForeignKey(rp => rp.RoleId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<RolePermission>()
                .HasOne(rp => rp.Permission)
                .WithMany(p => p.RolePermissions)
                .HasForeignKey(rp => rp.PermissionId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<UserRole>()
                .HasKey(ur => new { ur.CompanyUserId, ur.RoleId });

            modelBuilder.Entity<UserRole>()
                .HasOne(ur => ur.CompanyUser)
                .WithMany()
                .HasForeignKey(ur => ur.CompanyUserId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<UserRole>()
                .HasOne(ur => ur.Role)
                .WithMany()
                .HasForeignKey(ur => ur.RoleId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<UserRole>()
                .HasIndex(ur => new { ur.CompanyId, ur.CompanyUserId });

            // Who is seen at a site-limited member's sites, and where they have worked.
            // Declared so that the composites below do not replace it.
            modelBuilder.Entity<Schedule>().HasIndex(s => s.CompanyId);
            modelBuilder.Entity<Schedule>().HasIndex(s => new { s.CompanyId, s.LocationId, s.EndDate });
            modelBuilder.Entity<Schedule>().HasIndex(s => new { s.CompanyId, s.PersonId });
            modelBuilder.Entity<ScheduleShift>().HasIndex(s => new { s.CompanyId, s.LocationId, s.EndDate });
            modelBuilder.Entity<ShiftEvent>().HasIndex(e => new { e.CompanyId, e.LocationId, e.EventDate });

            modelBuilder.Entity<UserLocationScope>(e =>
            {
                e.ToTable("UserLocationScopes");
                e.HasIndex(s => new { s.CompanyId, s.CompanyUserId, s.LocationId }).IsUnique();
                e.HasOne<CompanyUser>().WithMany().HasForeignKey(s => s.CompanyUserId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne<Location>().WithMany().HasForeignKey(s => s.LocationId).OnDelete(DeleteBehavior.Cascade);
            });

            // Analytics read paths scan by company + date; these indexes keep aggregation fast.
            modelBuilder.Entity<ShiftEvent>()
                .HasIndex(e => new { e.CompanyId, e.EventDate });
            modelBuilder.Entity<ScheduleShift>()
                .HasIndex(s => new { s.CompanyId, s.StartDate });

            modelBuilder.Entity<CompanyUserProfile>()
                .HasKey(cup => cup.ProfileId);

            modelBuilder.Entity<CompanyUserProfile>()
                .Property(cup => cup.ProfileId)
                .ValueGeneratedOnAdd(); // DB IDENTITY column

            modelBuilder.Entity<CompanyUserProfile>()
                .HasIndex(cup => cup.CompanyUserId); // unique-ish index for lookups

            modelBuilder.Entity<CompanyUserProfile>()
                .HasIndex(cup => new { cup.CompanyId, cup.PersonId });

            modelBuilder.Entity<CompanyUserProfile>()
                .HasOne(cup => cup.CompanyUser)
                .WithMany()
                .HasForeignKey(cup => cup.CompanyUserId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<CompanyUserProfile>()
                .HasOne(cup => cup.Person)
                .WithMany()
                .HasForeignKey(cup => cup.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

            // Configure AuditHistory indexes for query performance
            modelBuilder.Entity<AuditHistory>()
                .HasIndex(a => new { a.CompanyId, a.EntityName, a.EntityId, a.ActionDate });
            
            modelBuilder.Entity<AuditHistory>()
                .HasIndex(a => new { a.CompanyId, a.ActionDate });

            modelBuilder.Entity<PersonCrew>()
                .ToTable("PersonCrews")
                .HasKey(pc => new { pc.PersonId, pc.CrewId });

            modelBuilder.Entity<PersonCrew>()
                .HasOne(pc => pc.Person)
                .WithMany(p => p.PersonCrews)
                .HasForeignKey(pc => pc.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<PersonCrew>()
                .HasOne(pc => pc.Crew)
                .WithMany(c => c.PersonCrews)
                .HasForeignKey(pc => pc.CrewId);

            modelBuilder.Entity<Schedule>()
                .HasOne(s => s.Company)
                .WithMany(c => c.Schedules)
                .HasForeignKey(s => s.CompanyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .IsRequired();

            modelBuilder.Entity<Schedule>()
                .HasOne(s => s.Location)
                .WithMany()
                .HasForeignKey(s => s.LocationId)
                .OnDelete(DeleteBehavior.ClientSetNull);

            modelBuilder.Entity<Schedule>()
                .HasOne(s => s.Area)
                .WithMany()
                .HasForeignKey(s => s.AreaId)
                .OnDelete(DeleteBehavior.ClientSetNull);

            modelBuilder.Entity<ScheduleShift>()
                .HasOne(ss => ss.Schedule)
                .WithMany(s => s.ScheduleShifts)
                .HasForeignKey(ss => ss.ScheduleId)
                .OnDelete(DeleteBehavior.Cascade); // Deleting a schedule should also delete its shifts

            modelBuilder.Entity<ScheduleShift>()
                .HasOne(ss => ss.Person)
                .WithMany() // Person has no ICollection<ScheduleShift>
                .HasForeignKey(ss => ss.PersonId)
                .OnDelete(DeleteBehavior.NoAction); // Prevents cycles

            modelBuilder.Entity<ScheduleShift>()
                .HasOne(ss => ss.TaskShift)
                .WithMany() // TaskShift has no ICollection<ScheduleShift>
                .HasForeignKey(ss => ss.TaskShiftId)
                .OnDelete(DeleteBehavior.NoAction); // Prevents cycles

            modelBuilder.Entity<ScheduleShift>()
                .HasOne(ss => ss.Location)
                .WithMany() // Location has no ICollection<ScheduleShift>
                .HasForeignKey(ss => ss.LocationId)
                .OnDelete(DeleteBehavior.NoAction); // Prevents cycles

            modelBuilder.Entity<ScheduleShift>()
                .HasOne(ss => ss.Area)
                .WithMany() // Area has no ICollection<ScheduleShift>
                .HasForeignKey(ss => ss.AreaId)
                .OnDelete(DeleteBehavior.NoAction); // Prevents cycles

            modelBuilder.Entity<ReplacementRequest>()
                .ToTable("ReplacementRequests");

            modelBuilder.Entity<ErrorReport>(e =>
            {
                e.ToTable("ErrorReports");
                e.HasIndex(r => new { r.Fingerprint, r.AppVersion }).IsUnique();
                e.HasIndex(r => r.FirstSeen);
                e.HasIndex(r => r.LastSeen);
            });
            modelBuilder.Entity<PendingFileDeletion>(e =>
            {
                e.ToTable("PendingFileDeletions");
                e.HasIndex(f => f.NextAttemptAt);
            });

            modelBuilder.Entity<PendingDepartureNotice>(e => e.ToTable("PendingDepartureNotices"));

            modelBuilder.Entity<ShiftOffer>(e =>
            {
                e.ToTable("ShiftOffers");
                e.HasIndex(o => new { o.RequestId, o.PersonId }).IsUnique();
                e.HasIndex(o => new { o.CompanyId, o.PersonId });
                e.HasOne<ReplacementRequest>().WithMany().HasForeignKey(o => o.RequestId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<TimeOffRequest>()
                .ToTable("TimeOffRequests")
                .HasOne(t => t.Person)
                .WithMany()
                .HasForeignKey(t => t.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<TimeOffRequest>()
                .HasOne(t => t.Approver)
                .WithMany()
                .HasForeignKey(t => t.ApprovedBy)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<TimeOffRequest>()
                .Property(t => t.HoursRequested)
                .HasPrecision(18, 2);

            modelBuilder.Entity<TimeOffRequest>()
                .Property(t => t.PtoBalanceBefore)
                .HasPrecision(18, 2);

            modelBuilder.Entity<TimeOffRequest>()
                .Property(t => t.PtoBalanceAfter)
                .HasPrecision(18, 2);

            modelBuilder.Entity<PTOLedger>()
                .ToTable("PTOLedger")
                .HasOne(l => l.Person)
                .WithMany()
                .HasForeignKey(l => l.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<PTOLedger>()
                .Property(l => l.HoursChange)
                .HasPrecision(18, 2);

            modelBuilder.Entity<PTOLedger>()
                .Property(l => l.BalanceAfter)
                .HasPrecision(18, 2);

            // Configure precision for Person PTO config fields
            modelBuilder.Entity<Person>()
                .Property(p => p.PtoAccrualRatePerMonth)
                .HasPrecision(18, 2);

            modelBuilder.Entity<Person>()
                .Property(p => p.PtoStartingBalance)
                .HasPrecision(18, 2);

            // Configure DeviceToken foreign keys to avoid cascade cycle
            modelBuilder.Entity<DeviceToken>()
                .HasOne(dt => dt.Company)
                .WithMany()
                .HasForeignKey(dt => dt.CompanyId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<DeviceToken>()
                .HasOne(dt => dt.Person)
                .WithMany()
                .HasForeignKey(dt => dt.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

            // Approval unique key (CompanyId, PersonId, Day)
            modelBuilder.Entity<ShiftSummaryApproval>()
                .HasIndex(a => new { a.CompanyId, a.PersonId, a.Day })
                .IsUnique();

            modelBuilder.Entity<ClockReminder>()
                .HasIndex(r => new { r.CompanyId, r.PersonId, r.Kind, r.ShiftAt })
                .IsUnique();

            modelBuilder.Entity<PunchCorrection>()
                .HasIndex(c => new { c.CompanyId, c.Day, c.PersonId });

            // CompanyUserProfile configuration
            modelBuilder.Entity<CompanyUserProfile>()
                .ToTable("CompanyUserProfiles")
                .HasIndex(cup => new { cup.CompanyId, cup.CompanyUserId, cup.RoleId })
                .IsUnique(); // Prevent duplicate role assignments

            modelBuilder.Entity<CompanyUserProfile>()
                .HasOne(cup => cup.CompanyUser)
                .WithMany()
                .HasForeignKey(cup => cup.CompanyUserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<CompanyUserProfile>()
                .HasOne(cup => cup.Company)
                .WithMany()
                .HasForeignKey(cup => cup.CompanyId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<CompanyUserProfile>()
                .HasOne(cup => cup.Role)
                .WithMany()
                .HasForeignKey(cup => cup.RoleId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<CompanyUserProfile>()
                .HasOne(cup => cup.Person)
                .WithMany()
                .HasForeignKey(cup => cup.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

            // ── v2 Content & Communication ────────────────────────────────────────

            // Bulletin
            modelBuilder.Entity<Bulletin>()
                .ToTable("Bulletins")
                .HasOne(b => b.CreatedBy)
                .WithMany()
                .HasForeignKey(b => b.CreatedByPersonId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Bulletin>()
                .HasOne(b => b.Location)
                .WithMany()
                .HasForeignKey(b => b.LocationId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Bulletin>()
                .HasIndex(b => new { b.CompanyId, b.Status });

            // BulletinRead — unique per person per bulletin
            modelBuilder.Entity<BulletinRead>()
                .ToTable("BulletinReads")
                .HasIndex(r => new { r.BulletinId, r.PersonId })
                .IsUnique();

            modelBuilder.Entity<BulletinRead>()
                .HasOne(r => r.Bulletin)
                .WithMany(b => b.Reads)
                .HasForeignKey(r => r.BulletinId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<BulletinRead>()
                .HasOne(r => r.Person)
                .WithMany()
                .HasForeignKey(r => r.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

            // LocationDailyReport — one per location per day
            modelBuilder.Entity<LocationDailyReport>()
                .ToTable("LocationDailyReports")
                .HasIndex(r => new { r.CompanyId, r.LocationId, r.ReportDate })
                .IsUnique();

            modelBuilder.Entity<LocationDailyReport>()
                .Property(r => r.TotalHours)
                .HasPrecision(18, 2);

            modelBuilder.Entity<LocationDailyReport>()
                .HasOne(r => r.Location)
                .WithMany()
                .HasForeignKey(r => r.LocationId)
                .OnDelete(DeleteBehavior.NoAction);

            // ReportMedia
            modelBuilder.Entity<ReportMedia>()
                .ToTable("ReportMedia")
                .HasOne(m => m.Report)
                .WithMany(r => r.Media)
                .HasForeignKey(m => m.ReportId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ReportMedia>()
                .HasOne(m => m.Person)
                .WithMany()
                .HasForeignKey(m => m.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

            // Document
            modelBuilder.Entity<Document>()
                .ToTable("Documents")
                .HasOne(d => d.UploadedBy)
                .WithMany()
                .HasForeignKey(d => d.UploadedByPersonId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Document>()
                .HasOne(d => d.Location)
                .WithMany()
                .HasForeignKey(d => d.LocationId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Document>()
                .HasIndex(d => new { d.CompanyId, d.Status, d.Type });

            // DocumentReadLog
            modelBuilder.Entity<DocumentReadLog>()
                .ToTable("DocumentReadLogs")
                .HasOne(l => l.Document)
                .WithMany(d => d.ReadLogs)
                .HasForeignKey(l => l.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<DocumentReadLog>()
                .HasOne(l => l.Person)
                .WithMany()
                .HasForeignKey(l => l.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

            // SafetyContent
            modelBuilder.Entity<SafetyContent>()
                .ToTable("SafetyContents")
                .HasOne(s => s.CreatedBy)
                .WithMany()
                .HasForeignKey(s => s.CreatedByPersonId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<SafetyContent>()
                .HasOne(s => s.Location)
                .WithMany()
                .HasForeignKey(s => s.LocationId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<SafetyContent>()
                .HasIndex(s => new { s.CompanyId, s.Status, s.ScheduledFor });

            // SafetyAcknowledgment — unique per person per content
            modelBuilder.Entity<SafetyAcknowledgment>()
                .ToTable("SafetyAcknowledgments")
                .HasIndex(a => new { a.SafetyContentId, a.PersonId })
                .IsUnique();

            modelBuilder.Entity<SafetyAcknowledgment>()
                .HasOne(a => a.SafetyContent)
                .WithMany(s => s.Acknowledgments)
                .HasForeignKey(a => a.SafetyContentId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<SafetyAcknowledgment>()
                .HasOne(a => a.Person)
                .WithMany()
                .HasForeignKey(a => a.PersonId)
                .OnDelete(DeleteBehavior.NoAction);

        }
    }
}