using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SFA.DAS.Payments.Model.Core.Entities;

public class ApprenticeshipConfiguration
    : IEntityTypeConfiguration<ApprenticeshipModel>
{
    public void Configure(EntityTypeBuilder<ApprenticeshipModel> builder)
    {
        builder.ToTable("Apprenticeship", "Payments2");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.AccountId).IsRequired();
        builder.Property(x => x.AgreedOnDate).IsRequired();
        builder.Property(x => x.Uln).IsRequired();
        builder.Property(x => x.Ukprn).IsRequired();
        builder.Property(x => x.EstimatedStartDate).IsRequired();
        builder.Property(x => x.EstimatedEndDate).IsRequired();
        builder.Property(x => x.Priority).IsRequired();
        builder.Property(x => x.Status).IsRequired();
        builder.Property(x => x.IsLevyPayer).IsRequired();
        builder.Property(x => x.CreationDate).IsRequired();
        builder.Property(x => x.ApprenticeshipEmployerType).IsRequired();
        builder.Property(x => x.CreationDate).HasDefaultValue();
        builder.Property(x => x.CourseCode);
        builder.Property(x => x.LearningType);
        builder.Property(x => x.CourseType);

        builder.Ignore(x => x.ApprenticeshipPriceEpisodes);
    }
}