using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using RoTam.Domain;

namespace RoTam.Infrastructure;

public sealed class AppUser : IdentityUser<Guid> { }

public sealed class CareerDbContext(DbContextOptions<CareerDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<UserProfile> Profiles => Set<UserProfile>();
    public DbSet<SubscriptionPlan> Plans => Set<SubscriptionPlan>();
    public DbSet<PlanPrice> Prices => Set<PlanPrice>();
    public DbSet<PlanFeature> Features => Set<PlanFeature>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<RefreshSession> RefreshSessions => Set<RefreshSession>();
    public DbSet<JobSource> JobSources => Set<JobSource>();
    public DbSet<JobSubmission> JobSubmissions => Set<JobSubmission>();
    public DbSet<JobListing> Jobs => Set<JobListing>();
    public DbSet<JobSourceLink> JobSourceLinks => Set<JobSourceLink>();
    public DbSet<SavedSearch> SavedSearches => Set<SavedSearch>();
    public DbSet<JobAlert> JobAlerts => Set<JobAlert>();
    public DbSet<JobView> JobViews => Set<JobView>();
    public DbSet<SearchStat> SearchStats => Set<SearchStat>();
    public DbSet<PublicJobAnnouncement> PublicJobs => Set<PublicJobAnnouncement>();
    public DbSet<KpssProfile> KpssProfiles => Set<KpssProfile>();
    public DbSet<KpssExamScore> KpssScores => Set<KpssExamScore>();
    public DbSet<CvDocument> Cvs => Set<CvDocument>();
    public DbSet<AiConsent> AiConsents => Set<AiConsent>();
    public DbSet<AiUsageCounter> AiUsageCounters => Set<AiUsageCounter>();
    public DbSet<AiUsageLog> AiUsageLogs => Set<AiUsageLog>();
    public DbSet<ProfileAnalysis> ProfileAnalyses => Set<ProfileAnalysis>();
    public DbSet<CareerConversation> Conversations => Set<CareerConversation>();
    public DbSet<CareerMessage> Messages => Set<CareerMessage>();
    public DbSet<MatchingConfiguration> MatchingConfigurations => Set<MatchingConfiguration>();
    public DbSet<JobEmbedding> JobEmbeddings => Set<JobEmbedding>();
    public DbSet<JobMatch> JobMatches => Set<JobMatch>();
    public DbSet<WhatsAppAccount> WhatsAppAccounts => Set<WhatsAppAccount>();
    public DbSet<WhatsAppMessage> WhatsAppMessages => Set<WhatsAppMessage>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<UserNotification> Notifications => Set<UserNotification>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<SubscriptionEvent> SubscriptionEvents => Set<SubscriptionEvent>();
    public DbSet<JobReference> JobReferences => Set<JobReference>();
    public DbSet<SavedJob> SavedJobs => Set<SavedJob>();
    public DbSet<JobApplication> Applications => Set<JobApplication>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<CareerRecommendation> CareerRecommendations => Set<CareerRecommendation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<DataRightsRequest> DataRightsRequests => Set<DataRightsRequest>();
    public DbSet<SystemConfigEntry> SystemConfigs => Set<SystemConfigEntry>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<AppUser>().HasIndex(x => x.NormalizedEmail).IsUnique();
        model.Entity<UserProfile>().HasKey(x => x.UserId);
        model.Entity<UserProfile>().HasOne<AppUser>().WithOne().HasForeignKey<UserProfile>(x => x.UserId);
        model.Entity<SubscriptionPlan>().HasIndex(x => x.Code).IsUnique();
        model.Entity<SubscriptionPlan>().Property(x => x.Code).HasMaxLength(50);
        model.Entity<SubscriptionPlan>().Property(x => x.Name).HasMaxLength(100);
        model.Entity<PlanFeature>().HasKey(x => new { x.PlanId, x.Feature });
        model.Entity<SubscriptionPlan>().HasMany(x => x.Features).WithOne().HasForeignKey(x => x.PlanId);
        model.Entity<SubscriptionPlan>().HasMany(x => x.Prices).WithOne().HasForeignKey(x => x.PlanId);
        model.Entity<PlanFeature>().Property(x => x.Feature).HasMaxLength(100);
        model.Entity<PlanPrice>().Property(x => x.Amount).HasPrecision(18, 2);
        model.Entity<PlanPrice>().HasIndex(x => new { x.PlanId, x.Period }).IsUnique();
        model.Entity<Subscription>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<Subscription>().HasOne<SubscriptionPlan>().WithMany().HasForeignKey(x => x.PlanId);
        model.Entity<Subscription>().HasIndex(x => new { x.UserId, x.Status, x.EndDate });
        model.Entity<Subscription>().HasIndex(x => new { x.PaymentProvider, x.ExternalSubscriptionId }).IsUnique();
        model.Entity<RefreshSession>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<RefreshSession>().HasIndex(x => x.TokenHash).IsUnique();
        model.Entity<RefreshSession>().HasIndex(x => x.FamilyId);
        model.Entity<JobSource>().HasIndex(x => x.Code).IsUnique();
        model.Entity<JobSource>().Property(x => x.Code).HasMaxLength(80);
        model.Entity<JobSource>().Property(x => x.AllowedHost).HasMaxLength(253);
        model.Entity<JobSource>().Property(x => x.FeedUrl).HasMaxLength(500);
        model.Entity<JobSource>().Property(x => x.TargetKind).HasConversion<string>();
        model.Entity<JobSource>().Property(x => x.Mode).HasConversion<string>();
        model.Entity<JobListing>().HasOne<JobSource>().WithMany().HasForeignKey(x => x.SourceId);
        model.Entity<JobListing>().Property(x => x.ExternalId).HasMaxLength(200);
        model.Entity<JobListing>().HasIndex(x => new { x.SourceId, x.ExternalId }).IsUnique();
        model.Entity<JobListing>().HasIndex(x => new { x.IsActive, x.ApplicationDeadline });
        model.Entity<JobListing>().Property(x => x.Category).HasMaxLength(40);
        model.Entity<JobListing>().Property(x => x.ApplyContact).HasMaxLength(200);
        model.Entity<JobListing>().Property(x => x.City).HasMaxLength(60);
        model.Entity<JobListing>().Property(x => x.District).HasMaxLength(60);
        model.Entity<JobListing>().Property(x => x.Seniority).HasMaxLength(20);
        model.Entity<JobListing>().Property(x => x.EducationLevel).HasConversion<string>().HasMaxLength(20);
        model.Entity<JobListing>().Property(x => x.Currency).HasMaxLength(3);
        model.Entity<JobListing>().Property(x => x.CompanyLogoUrl).HasMaxLength(1000);
        model.Entity<JobListing>().HasIndex(x => x.HubJobId).IsUnique();
        model.Entity<JobListing>().HasIndex(x => new { x.IsActive, x.PublishedAt });
        model.Entity<JobListing>().HasIndex(x => x.FirstSeenAt);
        model.Entity<JobListing>().HasOne<JobListing>().WithMany().HasForeignKey(x => x.MergedIntoId).OnDelete(DeleteBehavior.SetNull);
        model.Entity<JobSourceLink>().HasOne<JobListing>().WithMany().HasForeignKey(x => x.JobId);
        model.Entity<JobSourceLink>().Property(x => x.SourceCode).HasMaxLength(80);
        model.Entity<JobSourceLink>().Property(x => x.SourceName).HasMaxLength(250);
        model.Entity<JobSourceLink>().Property(x => x.Url).HasMaxLength(2048);
        model.Entity<JobSourceLink>().HasIndex(x => new { x.SourceCode, x.IsActive });
        model.Entity<SavedSearch>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<SavedSearch>().Property(x => x.Name).HasMaxLength(100);
        model.Entity<SavedSearch>().Property(x => x.Criteria).HasColumnType("jsonb");
        model.Entity<SavedSearch>().Property(x => x.EmailFrequency).HasConversion<string>().HasMaxLength(20);
        model.Entity<JobAlert>().HasKey(x => new { x.UserId, x.JobId });
        model.Entity<JobAlert>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<JobAlert>().HasOne<JobListing>().WithMany().HasForeignKey(x => x.JobId);
        model.Entity<JobAlert>().HasOne<SavedSearch>().WithMany().HasForeignKey(x => x.SavedSearchId).OnDelete(DeleteBehavior.SetNull);
        model.Entity<JobAlert>().HasIndex(x => new { x.EmailedAt, x.CreatedAt });
        model.Entity<JobView>().HasKey(x => new { x.UserId, x.Day, x.JobId });
        model.Entity<JobView>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<JobView>().HasIndex(x => x.Day);
        model.Entity<SearchStat>().HasKey(x => new { x.Day, x.Term });
        model.Entity<SearchStat>().Property(x => x.Term).HasMaxLength(80);
        model.Entity<JobSubmission>().Property(x => x.Company).HasMaxLength(250);
        model.Entity<JobSubmission>().Property(x => x.Title).HasMaxLength(250);
        model.Entity<JobSubmission>().Property(x => x.Category).HasMaxLength(40);
        model.Entity<JobSubmission>().Property(x => x.City).HasMaxLength(100);
        model.Entity<JobSubmission>().Property(x => x.Description).HasMaxLength(5000);
        model.Entity<JobSubmission>().Property(x => x.EmploymentType).HasMaxLength(80);
        model.Entity<JobSubmission>().Property(x => x.WorkModel).HasMaxLength(80);
        model.Entity<JobSubmission>().Property(x => x.SalaryRange).HasMaxLength(100);
        model.Entity<JobSubmission>().Property(x => x.ApplyContact).HasMaxLength(200);
        model.Entity<JobSubmission>().Property(x => x.SubmitterName).HasMaxLength(150);
        model.Entity<JobSubmission>().Property(x => x.SubmitterEmail).HasMaxLength(254);
        model.Entity<JobSubmission>().Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        model.Entity<JobSubmission>().HasIndex(x => new { x.Status, x.CreatedAt });
        model.Entity<JobListing>().HasIndex(x => new { x.IsActive, x.InTurkey, x.Category });
        model.Entity<PublicJobAnnouncement>().Property(x => x.Category).HasMaxLength(40);
        model.Entity<PublicJobAnnouncement>().HasOne<JobSource>().WithMany().HasForeignKey(x => x.SourceId);
        model.Entity<PublicJobAnnouncement>().Property(x => x.ExternalId).HasMaxLength(200);
        model.Entity<PublicJobAnnouncement>().HasIndex(x => new { x.SourceId, x.ExternalId }).IsUnique();
        model.Entity<PublicJobAnnouncement>().HasIndex(x => new { x.IsActive, x.ApplicationDeadline });
        model.Entity<PublicJobAnnouncement>().Property(x => x.EducationLevel).HasConversion<string>();
        model.Entity<PublicJobAnnouncement>().Property(x => x.MinimumScore).HasPrecision(5, 2);
        model.Entity<PublicJobAnnouncement>().Property(x => x.HistoricalBaseScore).HasPrecision(5, 2);
        model.Entity<KpssProfile>().HasKey(x => x.UserId);
        model.Entity<KpssProfile>().HasOne<AppUser>().WithOne().HasForeignKey<KpssProfile>(x => x.UserId);
        model.Entity<KpssProfile>().HasMany(x => x.Scores).WithOne().HasForeignKey(x => x.UserId);
        model.Entity<KpssProfile>().Property(x => x.EducationLevel).HasConversion<string>();
        model.Entity<KpssExamScore>().HasIndex(x => new { x.UserId, x.ScoreType, x.ExamYear }).IsUnique();
        model.Entity<KpssExamScore>().Property(x => x.Score).HasPrecision(5, 2);
        model.Entity<JobListing>().Property(x => x.MinimumSalary).HasPrecision(18, 2);
        model.Entity<JobListing>().Property(x => x.MaximumSalary).HasPrecision(18, 2);
        model.Entity<CvDocument>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<CvDocument>().HasIndex(x => new { x.UserId, x.CreatedAt });
        model.Entity<AiConsent>().HasKey(x => x.UserId);
        model.Entity<AiConsent>().HasOne<AppUser>().WithOne().HasForeignKey<AiConsent>(x => x.UserId);
        model.Entity<AiUsageCounter>().HasKey(x => new { x.UserId, x.Period });
        model.Entity<AiUsageCounter>().Property(x => x.Period).HasMaxLength(7);
        model.Entity<AiUsageCounter>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<AiUsageLog>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<AiUsageLog>().HasIndex(x => new { x.UserId, x.CreatedAt });
        model.Entity<ProfileAnalysis>().HasKey(x => x.UserId);
        model.Entity<ProfileAnalysis>().HasOne<AppUser>().WithOne().HasForeignKey<ProfileAnalysis>(x => x.UserId);
        model.Entity<CareerConversation>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<CareerConversation>().HasIndex(x => new { x.UserId, x.CreatedAt });
        model.Entity<CareerConversation>().HasMany(x => x.Messages).WithOne().HasForeignKey(x => x.ConversationId);
        model.Entity<CareerMessage>().HasIndex(x => new { x.ConversationId, x.CreatedAt });
        model.Entity<MatchingConfiguration>().HasData(new MatchingConfiguration());
        model.Entity<JobEmbedding>().HasKey(x => new { x.JobId, x.Model });
        model.Entity<JobEmbedding>().Property(x => x.Model).HasMaxLength(160);
        model.Entity<JobEmbedding>().HasOne<JobListing>().WithMany().HasForeignKey(x => x.JobId);
        model.Entity<JobMatch>().HasKey(x => new { x.UserId, x.JobId });
        model.Entity<JobMatch>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<JobMatch>().HasOne<JobListing>().WithMany().HasForeignKey(x => x.JobId);
        model.Entity<JobMatch>().HasIndex(x => new { x.UserId, x.Score });
        model.Entity<WhatsAppAccount>().HasKey(x => x.UserId);
        model.Entity<WhatsAppAccount>().HasOne<AppUser>().WithOne().HasForeignKey<WhatsAppAccount>(x => x.UserId);
        model.Entity<WhatsAppAccount>().Property(x => x.PhoneHash).HasMaxLength(64);
        model.Entity<WhatsAppAccount>().Property(x => x.ChallengeHash).HasMaxLength(64);
        model.Entity<WhatsAppAccount>().HasIndex(x => x.PhoneHash).IsUnique();
        model.Entity<WhatsAppAccount>().HasIndex(x => x.ChallengeHash).IsUnique();
        model.Entity<WhatsAppMessage>().Property(x => x.MetaId).HasMaxLength(250);
        model.Entity<WhatsAppMessage>().HasIndex(x => x.MetaId).IsUnique();
        model.Entity<WhatsAppMessage>().HasIndex(x => new { x.Status, x.CreatedAt });
        model.Entity<WhatsAppMessage>().HasOne<WhatsAppAccount>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<NotificationPreference>().HasKey(x => x.UserId);
        model.Entity<NotificationPreference>().HasOne<AppUser>().WithOne().HasForeignKey<NotificationPreference>(x => x.UserId);
        model.Entity<UserNotification>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<UserNotification>().Property(x => x.Kind).HasMaxLength(40);
        model.Entity<UserNotification>().HasIndex(x => new { x.UserId, x.Kind, x.ReferenceId }).IsUnique();
        model.Entity<UserNotification>().HasIndex(x => new { x.UserId, x.CreatedAt });

        model.Entity<Payment>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<Payment>().HasOne<Subscription>().WithMany().HasForeignKey(x => x.SubscriptionId);
        model.Entity<Payment>().HasOne<PlanPrice>().WithMany().HasForeignKey(x => x.PlanPriceId);
        model.Entity<Payment>().Property(x => x.Amount).HasPrecision(18, 2);
        model.Entity<Payment>().Property(x => x.Provider).HasMaxLength(40);
        model.Entity<Payment>().Property(x => x.ExternalPaymentId).HasMaxLength(160);
        model.Entity<Payment>().Property(x => x.Currency).HasMaxLength(10);
        model.Entity<Payment>().Property(x => x.Status).HasConversion<string>();
        model.Entity<Payment>().HasIndex(x => new { x.UserId, x.CreatedAt });
        model.Entity<Payment>().HasIndex(x => new { x.Provider, x.ExternalPaymentId }).IsUnique();

        model.Entity<PaymentTransaction>().HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId);
        model.Entity<PaymentTransaction>().Property(x => x.Amount).HasPrecision(18, 2);
        model.Entity<PaymentTransaction>().Property(x => x.Provider).HasMaxLength(40);
        model.Entity<PaymentTransaction>().Property(x => x.ExternalEventId).HasMaxLength(160);
        model.Entity<PaymentTransaction>().Property(x => x.PayloadHash).HasMaxLength(64);
        model.Entity<PaymentTransaction>().Property(x => x.Status).HasConversion<string>();
        model.Entity<PaymentTransaction>().HasIndex(x => new { x.Provider, x.ExternalEventId }).IsUnique();

        model.Entity<SubscriptionEvent>().HasOne<Subscription>().WithMany().HasForeignKey(x => x.SubscriptionId);
        model.Entity<SubscriptionEvent>().Property(x => x.EventType).HasMaxLength(60);
        model.Entity<SubscriptionEvent>().HasIndex(x => new { x.SubscriptionId, x.OccurredAt });

        model.Entity<JobReference>().Property(x => x.Kind).HasConversion<string>();
        model.Entity<JobReference>().HasOne<JobListing>().WithOne().HasForeignKey<JobReference>(x => x.PrivateJobId);
        model.Entity<JobReference>().HasOne<PublicJobAnnouncement>().WithOne().HasForeignKey<JobReference>(x => x.PublicJobId);
        model.Entity<JobReference>().HasIndex(x => x.PrivateJobId).IsUnique().HasFilter("\"PrivateJobId\" IS NOT NULL");
        model.Entity<JobReference>().HasIndex(x => x.PublicJobId).IsUnique().HasFilter("\"PublicJobId\" IS NOT NULL");

        model.Entity<SavedJob>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<SavedJob>().HasOne<JobReference>().WithMany().HasForeignKey(x => x.JobReferenceId);
        model.Entity<SavedJob>().HasIndex(x => new { x.UserId, x.JobReferenceId }).IsUnique();

        model.Entity<JobApplication>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<JobApplication>().HasOne<JobReference>().WithMany().HasForeignKey(x => x.JobReferenceId);
        model.Entity<JobApplication>().Property(x => x.Status).HasConversion<string>();
        model.Entity<JobApplication>().Property(x => x.Notes).HasMaxLength(2000);
        model.Entity<JobApplication>().HasIndex(x => new { x.UserId, x.JobReferenceId }).IsUnique();
        model.Entity<JobApplication>().HasIndex(x => new { x.UserId, x.UpdatedAt });

        model.Entity<PushDevice>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<PushDevice>().Property(x => x.Platform).HasConversion<string>();
        model.Entity<PushDevice>().Property(x => x.TokenHash).HasMaxLength(64);
        model.Entity<PushDevice>().HasIndex(x => x.TokenHash).IsUnique();
        model.Entity<PushDevice>().HasIndex(x => x.UserId);

        model.Entity<CareerRecommendation>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<CareerRecommendation>().Property(x => x.Kind).HasConversion<string>();
        model.Entity<CareerRecommendation>().Property(x => x.Title).HasMaxLength(200);
        model.Entity<CareerRecommendation>().HasIndex(x => new { x.UserId, x.Kind, x.CreatedAt });

        model.Entity<AuditLog>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.ActorUserId);
        model.Entity<AuditLog>().Property(x => x.Action).HasMaxLength(80);
        model.Entity<AuditLog>().Property(x => x.TargetType).HasMaxLength(80);
        model.Entity<AuditLog>().Property(x => x.TargetId).HasMaxLength(80);
        model.Entity<AuditLog>().Property(x => x.Summary).HasMaxLength(500);
        model.Entity<AuditLog>().HasIndex(x => x.CreatedAt);

        model.Entity<DataRightsRequest>().HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<DataRightsRequest>().Property(x => x.Type).HasConversion<string>();
        model.Entity<DataRightsRequest>().Property(x => x.Status).HasConversion<string>();
        model.Entity<DataRightsRequest>().HasIndex(x => new { x.UserId, x.RequestedAt });

        model.Entity<SystemConfigEntry>().HasKey(x => x.Key);
        model.Entity<SystemConfigEntry>().Property(x => x.Key).HasMaxLength(100);
        model.Entity<SystemConfigEntry>().Property(x => x.Value).HasMaxLength(2000);
        var plans = new[]
        {
            (Id: Guid.Parse("10000000-0000-0000-0000-000000000001"), Code: "starter", Name: "Başlangıç"),
            (Id: Guid.Parse("10000000-0000-0000-0000-000000000002"), Code: "professional", Name: "Profesyonel"),
            (Id: Guid.Parse("10000000-0000-0000-0000-000000000003"), Code: "premium", Name: "Premium")
        };
        var basic = new[] { "career_matching", "profile", "cv_analysis", "job_views", "saved_jobs", "saved_searches", "email_weekly" };
        var professional = basic.Concat(new[] { "kpss_eligibility", "whatsapp", "notifications", "roadmap", "applications", "ai_chat", "email_daily" });
        var premium = professional.Concat(new[] { "interview", "advanced_filters", "career_report", "email_instant" });
        var featureSets = new[] { basic.AsEnumerable(), professional, premium };
        for (var i = 0; i < plans.Length; i++)
        {
            var plan = plans[i];
            model.Entity<SubscriptionPlan>().HasData(new { plan.Id, plan.Code, plan.Name, IsActive = true });
            foreach (var feature in featureSets[i])
            {
                int? quota = feature switch
                {
                    "cv_analysis" => new[] { 3, 30, 100 }[i],
                    "career_matching" => new[] { 10, 50, 200 }[i],
                    "ai_chat" => new[] { 0, 50, 200 }[i],
                    "whatsapp" => new[] { 0, 50, 200 }[i],
                    "saved_searches" => new[] { 3, 10, 50 }[i],
                    _ => null
                };
                model.Entity<PlanFeature>().HasData(new { PlanId = plan.Id, Feature = feature, MonthlyQuota = quota });
            }
        }

        // Başlangıç Türkiye pazarı için erişilebilir 3 kademeli fiyatlandırma (Admin panelden güncellenebilir)
        (Guid PlanId, decimal Monthly, decimal Yearly, decimal OneTime)[] defaultPrices =
        [
            (plans[0].Id, 79m, 790m, 99m),
            (plans[1].Id, 149m, 1490m, 179m),
            (plans[2].Id, 249m, 2490m, 299m),
        ];
        var priceIndex = 1;
        foreach (var entry in defaultPrices)
        {
            foreach (var (period, amount) in new[] { ("monthly", entry.Monthly), ("yearly", entry.Yearly), ("one_time", entry.OneTime) })
            {
                model.Entity<PlanPrice>().HasData(new
                {
                    Id = Guid.Parse($"30000000-0000-0000-0000-{priceIndex:D12}"),
                    entry.PlanId,
                    Period = period,
                    Amount = amount,
                    Currency = "TRY",
                    IsActive = true
                });
                priceIndex++;
            }
        }

        // Otomatik zamanlanmış çekim için yetkili/açık kaynak tanımları
        model.Entity<JobSource>().HasData(
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000001"),
                Code = "remotive",
                Name = "Remotive Uzaktan İlanlar",
                AllowedHost = "remotive.com",
                FeedUrl = (string?)"https://remotive.com/api/remote-jobs?limit=50",
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000002"),
                Code = "arbeitnow",
                Name = "Arbeitnow Teknoloji & Uzaktan İlanlar",
                AllowedHost = "www.arbeitnow.com",
                FeedUrl = (string?)"https://www.arbeitnow.com/api/job-board-api",
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000003"),
                Code = "resmi-gazete",
                Name = "Resmî Gazete Personel Duyuruları (RSS)",
                AllowedHost = "www.resmigazete.gov.tr",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Public,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = false,
                IsEnabled = false
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000004"),
                Code = "jobicy",
                Name = "Jobicy Uzaktan İlanlar",
                AllowedHost = "jobicy.com",
                FeedUrl = (string?)"https://jobicy.com/api/v2/remote-jobs?count=50",
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000005"),
                Code = "himalayas",
                Name = "Himalayas Teknoloji İlanları",
                AllowedHost = "himalayas.app",
                FeedUrl = (string?)"https://himalayas.app/jobs/api?limit=50",
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000006"),
                Code = "linkedin",
                Name = "LinkedIn İş İlanları (Resmi Partner API)",
                AllowedHost = "www.linkedin.com",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = false
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000007"),
                Code = "iskur",
                Name = "İŞKUR İş İlanları (Kurumsal API)",
                AllowedHost = "www.iskur.gov.tr",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = false
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000008"),
                Code = "kariyer-net",
                Name = "Kariyer.net (İş Ortağı API)",
                AllowedHost = "www.kariyer.net",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = false
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000009"),
                Code = "kamu-ilan",
                Name = "Kamu İlan Portalı",
                AllowedHost = "kamuilan.sbb.gov.tr",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Public,
                Mode = JobSourceMode.Manual,
                HubManaged = false,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000010"),
                Code = "smartrecruiters-tr",
                Name = "Şirket kariyer sayfaları (SmartRecruiters)",
                AllowedHost = "jobs.smartrecruiters.com",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000011"),
                Code = "lever-tr",
                Name = "Şirket kariyer sayfaları (Lever)",
                AllowedHost = "jobs.lever.co",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000012"),
                Code = "jooble-tr",
                Name = "Jooble Türkiye",
                AllowedHost = "tr.jooble.org",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000013"),
                Code = "greenhouse-tr",
                Name = "Şirket kariyer sayfaları (Greenhouse)",
                AllowedHost = "job-boards.greenhouse.io",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000014"),
                Code = "ashby-tr",
                Name = "Şirket kariyer sayfaları (Ashby)",
                AllowedHost = "jobs.ashbyhq.com",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000015"),
                Code = "isveren",
                Name = "İşverenden doğrudan",
                AllowedHost = "rotam-web.onrender.com",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.Manual,
                HubManaged = false,
                IsEnabled = true
            },
            new
            {
                Id = Guid.Parse("20000000-0000-0000-0000-000000000016"),
                Code = "workable-tr",
                Name = "Şirket kariyer sayfaları (Workable)",
                AllowedHost = "apply.workable.com",
                FeedUrl = (string?)null,
                TargetKind = JobKind.Private,
                Mode = JobSourceMode.AuthorizedApi,
                HubManaged = true,
                IsEnabled = true
            });
    }
}
