using Aqua.Models;
using Microsoft.EntityFrameworkCore;

namespace Aqua.Data
{
    // Connects the C# models to the PostgreSQL database "aqua1"
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<User> Users => Set<User>();
        public DbSet<AppRole> AppRoles => Set<AppRole>();
        public DbSet<UserPermission> UserPermissions => Set<UserPermission>();
        public DbSet<Project> Projects => Set<Project>();
        public DbSet<ProjectReviewer> ProjectReviewers => Set<ProjectReviewer>();
        public DbSet<ProjectDocument> ProjectDocuments => Set<ProjectDocument>();
        public DbSet<ReviewDecision> ReviewDecisions => Set<ReviewDecision>();
        public DbSet<ProjectNote> ProjectNotes => Set<ProjectNote>();
        public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<Message> Messages => Set<Message>();
        public DbSet<AppSetting> AppSettings => Set<AppSetting>();

        protected override void OnModelCreating(ModelBuilder b)
        {
            base.OnModelCreating(b);

            b.Entity<User>().HasIndex(u => u.Email).IsUnique();
            b.Entity<AppRole>().HasIndex(r => r.Name).IsUnique();
            b.Entity<Project>().HasIndex(p => p.ReferenceNumber).IsUnique();

            // A user cannot have the same permission override twice
            b.Entity<UserPermission>().HasIndex(p => new { p.UserId, p.Permission }).IsUnique();
            b.Entity<UserPermission>().HasOne(p => p.User).WithMany(u => u.PermissionOverrides)
                .HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);

            // Project -> owner. Cannot delete a company that still has projects.
            b.Entity<Project>().HasOne(p => p.Organization).WithMany(u => u.SubmittedProjects)
                .HasForeignKey(p => p.OrganizationId).OnDelete(DeleteBehavior.Restrict);

            // Max 2 reviewers per project (checked in code); one row per reviewer
            b.Entity<ProjectReviewer>().HasIndex(r => new { r.ProjectId, r.ReviewerId }).IsUnique();
            b.Entity<ProjectReviewer>().HasOne(r => r.Project).WithMany(p => p.Reviewers)
                .HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Cascade);
            b.Entity<ProjectReviewer>().HasOne(r => r.Reviewer).WithMany(u => u.Assignments)
                .HasForeignKey(r => r.ReviewerId).OnDelete(DeleteBehavior.Cascade);

            b.Entity<ProjectDocument>().HasOne(d => d.Project).WithMany(p => p.Documents)
                .HasForeignKey(d => d.ProjectId).OnDelete(DeleteBehavior.Cascade);
            b.Entity<ProjectDocument>().HasOne(d => d.UploadedBy).WithMany()
                .HasForeignKey(d => d.UploadedById).OnDelete(DeleteBehavior.SetNull);

            // Decisions and notes belong to the project; the decision maker cannot be deleted
            b.Entity<ReviewDecision>().HasOne(d => d.Project).WithMany(p => p.Decisions)
                .HasForeignKey(d => d.ProjectId).OnDelete(DeleteBehavior.Cascade);
            b.Entity<ReviewDecision>().HasOne(d => d.User).WithMany()
                .HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Restrict);
            // One internal decision per reviewer per review cycle
            b.Entity<ReviewDecision>().HasIndex(d => new { d.ProjectId, d.UserId, d.Cycle, d.Level }).IsUnique();

            b.Entity<ProjectNote>().HasOne(n => n.Project).WithMany(p => p.Notes)
                .HasForeignKey(n => n.ProjectId).OnDelete(DeleteBehavior.Cascade);
            b.Entity<ProjectNote>().HasOne(n => n.User).WithMany()
                .HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Restrict);

            // History survives deletes
            b.Entity<ActivityLog>().HasOne(a => a.Project).WithMany(p => p.Activities)
                .HasForeignKey(a => a.ProjectId).OnDelete(DeleteBehavior.SetNull);
            b.Entity<ActivityLog>().HasOne(a => a.User).WithMany()
                .HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.SetNull);

            b.Entity<Notification>().HasOne(n => n.User).WithMany()
                .HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);

            b.Entity<Message>().HasOne(m => m.Sender).WithMany()
                .HasForeignKey(m => m.SenderId).OnDelete(DeleteBehavior.Cascade);
            b.Entity<Message>().HasOne(m => m.Recipient).WithMany()
                .HasForeignKey(m => m.RecipientId).OnDelete(DeleteBehavior.Cascade);
        }
    }
}
