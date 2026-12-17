using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using SFA.DAS.Payments.Application.Repositories;
using SFA.DAS.Payments.DataLocks.Application.Repositories;
using SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Application.UnitTests.Repositories
{
    [TestFixture]
    public class ApprenticeshipEmploymentVerificationRepositoryInstalmentTests
    {
        private const long ApprenticeshipId = 123;

        private DbContextOptions<PaymentsDataContext> options;
        private ApprenticeshipEmploymentVerificationRepository sut;

        [SetUp]
        public void SetUp()
        {
            options = new DbContextOptionsBuilder<PaymentsDataContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            sut = new ApprenticeshipEmploymentVerificationRepository(new PaymentsDataContext(options));
        }

        [TearDown]
        public void TearDown()
        {
            sut.Dispose();
        }

        [TestCase(EmploymentInstalment.First)]
        [TestCase(EmploymentInstalment.Second)]
        public async Task ResetInstalment_Sets_Pending_And_Correlation_Id_When_Not_Checked(EmploymentInstalment instalment)
        {
            await Seed(NewRecord());
            var correlationId = Guid.NewGuid();

            var result = await sut.ResetInstalment(ApprenticeshipId, correlationId, instalment);

            result.Should().BeTrue();
            var stored = await Load();
            StatusOf(stored, instalment).Should().Be((byte)EmploymentValidationStatus.Pending);
            CorrelationIdOf(stored, instalment).Should().Be(correlationId);
        }

        [TestCase(EmploymentInstalment.First, EmploymentInstalment.Second)]
        [TestCase(EmploymentInstalment.Second, EmploymentInstalment.First)]
        public async Task ResetInstalment_Leaves_The_Other_Instalment_Unchanged(EmploymentInstalment reset, EmploymentInstalment other)
        {
            await Seed(NewRecord());

            await sut.ResetInstalment(ApprenticeshipId, Guid.NewGuid(), reset);

            var stored = await Load();
            StatusOf(stored, other).Should().Be((byte)EmploymentValidationStatus.NotChecked);
            CorrelationIdOf(stored, other).Should().BeNull();
        }

        [Test]
        public async Task ResetInstalment_Leaves_Pre_Employment_Unchanged()
        {
            var record = NewRecord();
            var preEmploymentCorrelationId = Guid.NewGuid();
            record.PreEmploymentStatus = (byte)EmploymentValidationStatus.NotEmployed;
            record.PreEmploymentCorrelationId = preEmploymentCorrelationId;
            await Seed(record);

            await sut.ResetInstalment(ApprenticeshipId, Guid.NewGuid(), EmploymentInstalment.First);

            var stored = await Load();
            stored.PreEmploymentStatus.Should().Be((byte)EmploymentValidationStatus.NotEmployed);
            stored.PreEmploymentCorrelationId.Should().Be(preEmploymentCorrelationId);
        }

        [TestCase(EmploymentInstalment.First, EmploymentValidationStatus.Pending)]
        [TestCase(EmploymentInstalment.First, EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentInstalment.First, EmploymentValidationStatus.NotEmployed)]
        [TestCase(EmploymentInstalment.Second, EmploymentValidationStatus.Pending)]
        [TestCase(EmploymentInstalment.Second, EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentInstalment.Second, EmploymentValidationStatus.NotEmployed)]
        public async Task ResetInstalment_Returns_False_And_Changes_Nothing_When_Status_Is_Not_Not_Checked(
            EmploymentInstalment instalment,
            EmploymentValidationStatus existingStatus)
        {
            var record = NewRecord();
            var existingCorrelationId = Guid.NewGuid();
            SetStatus(record, instalment, existingStatus);
            SetCorrelationId(record, instalment, existingCorrelationId);
            await Seed(record);

            var result = await sut.ResetInstalment(ApprenticeshipId, Guid.NewGuid(), instalment);

            result.Should().BeFalse();
            var stored = await Load();
            StatusOf(stored, instalment).Should().Be((byte)existingStatus);
            CorrelationIdOf(stored, instalment).Should().Be(existingCorrelationId);
        }

        [Test]
        public async Task ResetInstalment_Returns_False_When_No_Record_Exists()
        {
            var result = await sut.ResetInstalment(ApprenticeshipId, Guid.NewGuid(), EmploymentInstalment.First);

            result.Should().BeFalse();
        }

        [TestCase(EmploymentInstalment.First, EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentInstalment.First, EmploymentValidationStatus.NotEmployed)]
        [TestCase(EmploymentInstalment.Second, EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentInstalment.Second, EmploymentValidationStatus.NotEmployed)]
        public async Task SetInstalmentStatus_Updates_Status_When_Correlation_Id_Matches(
            EmploymentInstalment instalment,
            EmploymentValidationStatus status)
        {
            var record = NewRecord();
            var correlationId = Guid.NewGuid();
            SetStatus(record, instalment, EmploymentValidationStatus.Pending);
            SetCorrelationId(record, instalment, correlationId);
            await Seed(record);

            var result = await sut.SetInstalmentStatus(correlationId, ApprenticeshipId, instalment, status);

            result.Should().BeTrue();
            var stored = await Load();
            StatusOf(stored, instalment).Should().Be((byte)status);
        }

        [Test]
        public async Task SetInstalmentStatus_Returns_False_And_Changes_Nothing_When_Correlation_Id_Does_Not_Match()
        {
            var record = NewRecord();
            record.FirstHiringGrantStatus = (byte)EmploymentValidationStatus.Pending;
            record.FirstHiringGrantCorrelationId = Guid.NewGuid();
            await Seed(record);

            var result = await sut.SetInstalmentStatus(
                Guid.NewGuid(), ApprenticeshipId, EmploymentInstalment.First, EmploymentValidationStatus.Employed);

            result.Should().BeFalse();
            (await Load()).FirstHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.Pending);
        }

        [Test]
        public async Task SetInstalmentStatus_Returns_False_When_Correlation_Id_Belongs_To_The_Other_Instalment()
        {
            var record = NewRecord();
            var correlationId = Guid.NewGuid();
            record.SecondHiringGrantStatus = (byte)EmploymentValidationStatus.Pending;
            record.SecondHiringGrantCorrelationId = correlationId;
            await Seed(record);

            var result = await sut.SetInstalmentStatus(
                correlationId, ApprenticeshipId, EmploymentInstalment.First, EmploymentValidationStatus.Employed);

            result.Should().BeFalse();
            var stored = await Load();
            stored.FirstHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);
            stored.SecondHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.Pending);
        }

        [Test]
        public async Task SetInstalmentStatus_Returns_False_When_No_Record_Exists()
        {
            var result = await sut.SetInstalmentStatus(
                Guid.NewGuid(), ApprenticeshipId, EmploymentInstalment.First, EmploymentValidationStatus.Employed);

            result.Should().BeFalse();
        }

        [TestCase(EmploymentInstalment.First)]
        [TestCase(EmploymentInstalment.Second)]
        public async Task GetByInstalmentCorrelationId_Finds_The_Record_By_Either_Instalment(EmploymentInstalment instalment)
        {
            var record = NewRecord();
            var correlationId = Guid.NewGuid();
            SetCorrelationId(record, instalment, correlationId);
            await Seed(record);

            var result = await sut.GetByInstalmentCorrelationId(correlationId);

            result.Should().NotBeNull();
            result.ApprenticeshipId.Should().Be(ApprenticeshipId);
        }

        [Test]
        public async Task GetByInstalmentCorrelationId_Returns_Null_When_Nothing_Matches()
        {
            await Seed(NewRecord());

            var result = await sut.GetByInstalmentCorrelationId(Guid.NewGuid());

            result.Should().BeNull();
        }

        [Test]
        public async Task GetByInstalmentCorrelationId_Does_Not_Match_The_Pre_Employment_Correlation_Id()
        {
            var record = NewRecord();
            var correlationId = Guid.NewGuid();
            record.PreEmploymentCorrelationId = correlationId;
            await Seed(record);

            var result = await sut.GetByInstalmentCorrelationId(correlationId);

            result.Should().BeNull();
        }

        [Test]
        public async Task ResetInstalment_Throws_For_An_Undefined_Instalment()
        {
            await Seed(NewRecord());

            Func<Task> act = () => sut.ResetInstalment(ApprenticeshipId, Guid.NewGuid(), (EmploymentInstalment)99);

            await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        }

        [Test]
        public async Task ResetInstalment_With_An_Undefined_Instalment_Throws()
        {
            await Seed(NewRecord());

            Func<Task> act = () => sut.ResetInstalment(ApprenticeshipId, Guid.NewGuid(), (EmploymentInstalment)99);

            await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        }

        [Test]
        public async Task SetInstalmentStatus_With_An_Undefined_Instalment_Throws()
        {
            await Seed(NewRecord());

            Func<Task> act = () => sut.SetInstalmentStatus(Guid.NewGuid(), ApprenticeshipId, (EmploymentInstalment)99, EmploymentValidationStatus.Employed);

            await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        }

        private static ApprenticeshipEmploymentVerificationModel NewRecord()
        {
            return new ApprenticeshipEmploymentVerificationModel
            {
                ApprenticeshipId = ApprenticeshipId,
                PreEmploymentStatus = (byte)EmploymentValidationStatus.Employed,
                PreEmploymentCorrelationId = null,
                FirstHiringGrantStatus = (byte)EmploymentValidationStatus.NotChecked,
                SecondHiringGrantStatus = (byte)EmploymentValidationStatus.NotChecked,
                CreationDate = DateTime.UtcNow,
                UpdateDate = DateTime.UtcNow
            };
        }

        private async Task Seed(ApprenticeshipEmploymentVerificationModel record)
        {
            using var seedContext = new PaymentsDataContext(options);
            seedContext.ApprenticeshipEmploymentVerification.Add(record);
            await seedContext.SaveChangesAsync();
        }

        private async Task<ApprenticeshipEmploymentVerificationModel> Load()
        {
            using var readContext = new PaymentsDataContext(options);
            return await readContext.ApprenticeshipEmploymentVerification.AsNoTracking()
                .SingleAsync(x => x.ApprenticeshipId == ApprenticeshipId);
        }

        private static byte StatusOf(ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment)
        {
            return instalment == EmploymentInstalment.First ? record.FirstHiringGrantStatus : record.SecondHiringGrantStatus;
        }

        private static Guid? CorrelationIdOf(ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment)
        {
            return instalment == EmploymentInstalment.First ? record.FirstHiringGrantCorrelationId : record.SecondHiringGrantCorrelationId;
        }

        private static void SetStatus(ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment, EmploymentValidationStatus status)
        {
            if (instalment == EmploymentInstalment.First)
            {
                record.FirstHiringGrantStatus = (byte)status;
            }
            else
            {
                record.SecondHiringGrantStatus = (byte)status;
            }
        }

        private static void SetCorrelationId(ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment, Guid correlationId)
        {
            if (instalment == EmploymentInstalment.First)
            {
                record.FirstHiringGrantCorrelationId = correlationId;
            }
            else
            {
                record.SecondHiringGrantCorrelationId = correlationId;
            }
        }
    }
}
