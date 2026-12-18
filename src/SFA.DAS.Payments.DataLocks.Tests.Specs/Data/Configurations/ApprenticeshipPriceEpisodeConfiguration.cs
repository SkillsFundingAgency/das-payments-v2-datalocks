using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.Data.Configurations
{
    public class ApprenticeshipPriceEpisodeConfiguration : IEntityTypeConfiguration<ApprenticeshipPriceEpisodeModel>
    {
        public void Configure(EntityTypeBuilder<ApprenticeshipPriceEpisodeModel> builder)
        {
            builder.ToTable("ApprenticeshipPriceEpisode", "Payments2");

            builder.HasKey(x => x.Id);

            builder.Property(x => x.ApprenticeshipId).IsRequired();
            builder.Property(x => x.StartDate).IsRequired();
            builder.Property(x => x.EndDate);
            builder.Property(x => x.Cost).IsRequired();
            builder.Property(x => x.Removed).IsRequired();
        }
    }
}