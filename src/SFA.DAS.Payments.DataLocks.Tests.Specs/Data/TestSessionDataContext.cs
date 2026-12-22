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
        public virtual DbSet<ApprenticeshipModel> Apprenticeship { get; set; }
        public virtual DbSet<ApprenticeshipPriceEpisodeModel> ApprenticeshipPriceEpisode { get; set; }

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
            modelBuilder.ApplyConfiguration(new ApprenticeshipPriceEpisodeConfiguration());
        }

        public async Task AddEarningDetailsToApprenticeshipAsync(
            long apprenticeshipId,
            long uln,
            DateTime startDate,
            long standardCode,
            int programmeType,
            decimal cost,
            ApprenticeshipEmployerType employerType)
        {
            var apprenticeship = await Apprenticeship.SingleAsync(x => x.Id == apprenticeshipId);

            apprenticeship.ApprenticeshipEmployerType = employerType;
            // Mirrors the approval mapping in DataLocksProfile; a false value fails DLOCK_11 for non-levy employers.
            apprenticeship.IsLevyPayer = true;
            apprenticeship.Uln = uln;
            apprenticeship.EstimatedStartDate = startDate.Date;
            apprenticeship.StandardCode = standardCode;
            apprenticeship.ProgrammeType = programmeType;
            apprenticeship.FrameworkCode = 0;
            apprenticeship.PathwayCode = 0;

            await ApprenticeshipPriceEpisode.AddAsync(new ApprenticeshipPriceEpisodeModel
            {
                ApprenticeshipId = apprenticeshipId,
                StartDate = startDate.Date,
                EndDate = null,
                Cost = cost,
                Removed = false
            });

            await SaveChangesAsync();
        }

        public async Task ClearApprenticeshipPriceEpisodesAsync(long apprenticeshipId)
        {
            var priceEpisodes = await ApprenticeshipPriceEpisode
                .Where(x => x.ApprenticeshipId == apprenticeshipId)
                .ToListAsync();

            ApprenticeshipPriceEpisode.RemoveRange(priceEpisodes);
            await SaveChangesAsync();
        }

        public async Task AddApprenticeshipEmploymentVerificationAsync(
            long apprenticeshipId,
            Guid correlationId,
            EmploymentValidationStatus status,
            EmploymentValidationStatus firstHiringGrantStatus = EmploymentValidationStatus.NotChecked)
        {
            var now = DateTime.UtcNow;
            await ApprenticeshipEmploymentVerification.AddAsync(
                new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = apprenticeshipId,
                    PreEmploymentCorrelationId = correlationId,
                    PreEmploymentStatus = (byte)status,
                    FirstHiringGrantCorrelationId = correlationId,
                    FirstHiringGrantStatus = (byte)firstHiringGrantStatus,
                    SecondHiringGrantCorrelationId = correlationId,
                    SecondHiringGrantStatus = (byte)EmploymentValidationStatus.NotChecked,
                    CreationDate = now,
                    UpdateDate = now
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