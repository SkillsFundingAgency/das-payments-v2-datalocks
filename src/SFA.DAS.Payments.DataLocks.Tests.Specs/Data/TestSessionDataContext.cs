using Microsoft.EntityFrameworkCore;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Data.Configurations;
using SFA.DAS.Payments.Model.Core.Entities;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.Data
{
    public class TestSessionDataContext : DbContext
    {
        private readonly string connectionString;

        public virtual DbSet<ApprenticeshipEmploymentVerificationModel> ApprenticeshipEmploymentVerification { get; set; }
        public virtual DbSet<ApprenticeshipEmploymentVerificationHistoryModel> ApprenticeshipEmploymentVerificationHistory { get; set; }
        public virtual DbSet<ApprenticeshipModel> Apprenticeship { get; set; }

        public TestSessionDataContext(string connectionString)
        {
            this.connectionString = connectionString;
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlServer(connectionString, options => options.CommandTimeout(600));
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.HasDefaultSchema("Payments2");
            modelBuilder.ApplyConfiguration(new ApprenticeshipConfiguration());
            modelBuilder.ApplyConfiguration(new ApprenticeshipEmploymentVerificationConfiguration());
        }

        public async Task AddApprenticeshipEmploymentVerificationAsync(
            long apprenticeshipId,
            Guid correlationId,
            EmploymentValidationStatus status)
        {
            await ApprenticeshipEmploymentVerification.AddAsync(
                new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = apprenticeshipId,
                    PreEmploymentCorrelationId = correlationId,
                    PreEmploymentStatus = (byte)status,
                    FirstHiringGrantCorrelationId = null,
                    FirstHiringGrantStatus = (byte)EmploymentValidationStatus.NotChecked,
                    SecondHiringGrantCorrelationId = null,
                    SecondHiringGrantStatus = (byte)EmploymentValidationStatus.NotChecked,
                    CreationDate = DateTime.UtcNow,
                    UpdateDate = DateTime.UtcNow
                });

            await SaveChangesAsync();
        }

        public async Task ClearApprenticeshipAsync(long apprenticeshipId)
        {
            var apprenticeship = await Apprenticeship
                .SingleOrDefaultAsync(x => x.Id == apprenticeshipId);

            if (apprenticeship != null)
            {
                Apprenticeship.Remove(apprenticeship);
                await SaveChangesAsync();
            }
        }

        public async Task ClearApprenticeshipEmploymentVerificationAsync(long apprenticeshipId)
        {
            var records = await ApprenticeshipEmploymentVerification
                .Where(x => x.ApprenticeshipId == apprenticeshipId)
                .ToListAsync();

            ApprenticeshipEmploymentVerification.RemoveRange(records);
            await SaveChangesAsync();
        }

        public async Task ClearApprenticeshipEmploymentVerificationHistoryAsync(long apprenticeshipId)
        {
            var records = await ApprenticeshipEmploymentVerificationHistory
                .Where(x => x.ApprenticeshipId == apprenticeshipId)
                .ToListAsync();

            ApprenticeshipEmploymentVerificationHistory.RemoveRange(records);
            await SaveChangesAsync();
        }

        public async Task AddApprenticeshipAsync(ApprenticeshipCreatedEvent apprenticeship)
        {
            var model = new ApprenticeshipModel
            {
                Id = apprenticeship.ApprenticeshipId,
                AccountId = apprenticeship.AccountId,
                AgreedOnDate = apprenticeship.AgreedOn.Date,
                Uln = long.Parse(apprenticeship.Uln),
                Ukprn = apprenticeship.ProviderId,

                EstimatedStartDate = apprenticeship.StartDate.Date,
                EstimatedEndDate = apprenticeship.EndDate.Date,

                Priority = 1,
                Status = ApprenticeshipStatus.Active,

                IsLevyPayer =
                    apprenticeship.ApprenticeshipEmployerTypeOnApproval ==
                    CommitmentsV2.Types.ApprenticeshipEmployerType.Levy,

                CreationDate = DateTime.UtcNow,

                ApprenticeshipEmployerType = ApprenticeshipEmployerType.NonLevy,

                LearningType = LearningType.Apprenticeship
            };

            await Apprenticeship.AddAsync(model);
            await SaveChangesAsync();
        }
    }
}