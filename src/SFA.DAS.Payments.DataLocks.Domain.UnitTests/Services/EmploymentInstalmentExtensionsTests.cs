using System;
using FluentAssertions;
using NUnit.Framework;
using SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Domain.UnitTests.Services
{
    [TestFixture]
    public class EmploymentInstalmentExtensionsTests
    {
        private const byte FirstStatus = 2;
        private const byte SecondStatus = 3;
        private const EmploymentInstalment UndefinedInstalment = (EmploymentInstalment)99;

        private static readonly Guid FirstCorrelationId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        private static readonly Guid SecondCorrelationId = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");

        private ApprenticeshipEmploymentVerificationModel record;

        [SetUp]
        public void SetUp()
        {
            record = new ApprenticeshipEmploymentVerificationModel
            {
                FirstHiringGrantStatus = FirstStatus,
                FirstHiringGrantCorrelationId = FirstCorrelationId,
                SecondHiringGrantStatus = SecondStatus,
                SecondHiringGrantCorrelationId = SecondCorrelationId
            };
        }

        [TestCase(EmploymentInstalment.First, FirstStatus)]
        [TestCase(EmploymentInstalment.Second, SecondStatus)]
        public void GetInstalmentStatus_Returns_The_Status_Of_The_Requested_Instalment(EmploymentInstalment instalment, byte expected)
        {
            record.GetInstalmentStatus(instalment).Should().Be(expected);
        }

        [Test]
        public void GetInstalmentStatus_With_An_Undefined_Instalment_Throws()
        {
            Action act = () => record.GetInstalmentStatus(UndefinedInstalment);

            act.Should().Throw<ArgumentOutOfRangeException>();
        }

        [Test]
        public void GetInstalmentCorrelationId_Returns_The_Correlation_Id_Of_The_Requested_Instalment()
        {
            record.GetInstalmentCorrelationId(EmploymentInstalment.First).Should().Be(FirstCorrelationId);
            record.GetInstalmentCorrelationId(EmploymentInstalment.Second).Should().Be(SecondCorrelationId);
        }

        [Test]
        public void GetInstalmentCorrelationId_With_An_Undefined_Instalment_Throws()
        {
            Action act = () => record.GetInstalmentCorrelationId(UndefinedInstalment);

            act.Should().Throw<ArgumentOutOfRangeException>();
        }

        [Test]
        public void SetInstalmentStatus_Changes_Only_The_Requested_Instalment()
        {
            record.SetInstalmentStatus(EmploymentInstalment.First, 5);

            record.FirstHiringGrantStatus.Should().Be(5);
            record.SecondHiringGrantStatus.Should().Be(SecondStatus);

            record.SetInstalmentStatus(EmploymentInstalment.Second, 4);

            record.FirstHiringGrantStatus.Should().Be(5);
            record.SecondHiringGrantStatus.Should().Be(4);
        }

        [Test]
        public void SetInstalmentStatus_With_An_Undefined_Instalment_Throws_And_Changes_Nothing()
        {
            Action act = () => record.SetInstalmentStatus(UndefinedInstalment, 5);

            act.Should().Throw<ArgumentOutOfRangeException>();
            record.FirstHiringGrantStatus.Should().Be(FirstStatus);
            record.SecondHiringGrantStatus.Should().Be(SecondStatus);
        }

        [Test]
        public void SetInstalmentCorrelationId_Changes_Only_The_Requested_Instalment()
        {
            var replacement = Guid.Parse("e4eaaaf2-d142-11e1-b3e4-080027620cdd");

            record.SetInstalmentCorrelationId(EmploymentInstalment.Second, replacement);

            record.SecondHiringGrantCorrelationId.Should().Be(replacement);
            record.FirstHiringGrantCorrelationId.Should().Be(FirstCorrelationId);

            record.SetInstalmentCorrelationId(EmploymentInstalment.First, replacement);

            record.FirstHiringGrantCorrelationId.Should().Be(replacement);
        }

        [Test]
        public void SetInstalmentCorrelationId_With_An_Undefined_Instalment_Throws_And_Changes_Nothing()
        {
            Action act = () => record.SetInstalmentCorrelationId(UndefinedInstalment, Guid.NewGuid());

            act.Should().Throw<ArgumentOutOfRangeException>();
            record.FirstHiringGrantCorrelationId.Should().Be(FirstCorrelationId);
            record.SecondHiringGrantCorrelationId.Should().Be(SecondCorrelationId);
        }
    }
}
