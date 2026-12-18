using Autofac;
using Autofac.Extras.Moq;
using AutoMapper;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using SFA.DAS.Payments.Application.Messaging;
using SFA.DAS.Payments.DataLocks.Application.Mapping;
using SFA.DAS.Payments.DataLocks.Application.Services;
using SFA.DAS.Payments.DataLocks.Domain.Models;
using SFA.DAS.Payments.DataLocks.Domain.Services.CourseValidation;
using SFA.DAS.Payments.DataLocks.Domain.Services.LearnerMatching;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.EarningEvents.Messages.Events;
using SFA.DAS.Payments.Messages.Common.Events;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;
using SFA.DAS.Payments.Model.Core.Incentives;
using SFA.DAS.Payments.Model.Core.OnProgramme;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SFA.DAS.Payments.DataLocks.Application.UnitTests.Services
{
    [TestFixture]
    public class GSLDataLockProcessorTests
    {
        private const long Uln = 123;
        private const long Ukprn = 123;
        private const int AcademicYear = 1819;

        private AutoMock mocker;
        private IMapper mapper;
        private GSLApprenticeshipEarningsEvent earningEvent;
        private LearningAim aim;
        private List<ApprenticeshipModel> apprenticeships;
        private Mock<ILearnerMatcher> learnerMatcherMock;
        private Mock<IOnProgrammeAndIncentiveEarningPeriodsValidationProcessor> validationMock;

        [OneTimeSetUp]
        public void Initialise()
        {
            var configuration = new MapperConfiguration(cfg =>
                cfg.AddProfile<DataLocksProfile>());

            configuration.AssertConfigurationIsValid();
            mapper = configuration.CreateMapper();
        }

        [SetUp]
        public void Setup()
        {
            aim = new LearningAim();

            mocker = AutoMock.GetLoose(cfg =>
                cfg.RegisterInstance(mapper).As<IMapper>());

            apprenticeships = new List<ApprenticeshipModel>
            {
                new ApprenticeshipModel
                {
                    Id = 1,
                    AccountId = 456,
                    Uln = Uln,
                    Ukprn = Ukprn
                }
            };

            earningEvent = CreateTestEarningEvent(aim);

            learnerMatcherMock = mocker.Mock<ILearnerMatcher>();
            learnerMatcherMock
                .Setup(x => x.MatchLearner(Ukprn, Uln))
                .ReturnsAsync(new LearnerMatchResult
                {
                    Apprenticeships = apprenticeships
                });

            validationMock =
                mocker.Mock<IOnProgrammeAndIncentiveEarningPeriodsValidationProcessor>();

            mocker.Mock<IDuplicateEarningEventService>()
                .Setup(x => x.IsDuplicate(
                    It.IsAny<IPaymentsEvent>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
        }

        [Test]
        public async Task ValidGslEarningsAreReturnedAsPayable()
        {
            var validPeriod = earningEvent.OnProgrammeEarnings
                .Single()
                .Periods
                .Single();

            SetupValidationResult(
                new List<EarningPeriod> { validPeriod },
                new List<EarningPeriod>());

            var processor = mocker.Create<DataLockProcessor>();

            var events = await processor.GetPaymentEvents(
                earningEvent,
                CancellationToken.None);

            events.Should().ContainSingle();

            var payableEvent = events
                .OfType<PayableEarningEvent>()
                .Single();

            payableEvent.OnProgrammeEarnings
                .Single()
                .Periods
                .Should()
                .ContainSingle();

            payableEvent.FundingPlatformType
                .Should()
                .Be(FundingPlatformType.DigitalApprenticeshipService);

            payableEvent.ExternalEarningsId
                .Should()
                .Be(earningEvent.ExternalEarningsId);
        }

        [Test]
        public async Task GslEarningsReportedWithDlock12AreReturnedAsNonPayable()
        {
            var pausedPeriod = earningEvent.OnProgrammeEarnings
                .Single()
                .Periods
                .Single();

            pausedPeriod.DataLockFailures = new List<DataLockFailure>
            {
                new DataLockFailure
                {
                    DataLockError = DataLockErrorCode.DLOCK_12
                }
            };

            SetupValidationResult(
                new List<EarningPeriod>(),
                new List<EarningPeriod> { pausedPeriod });

            var processor = mocker.Create<DataLockProcessor>();

            var events = await processor.GetPaymentEvents(
                earningEvent,
                CancellationToken.None);

            events.Should().ContainSingle();

            var nonPayableEvent = events
                .OfType<EarningFailedDataLockMatching>()
                .Single();

            var failedPeriod = nonPayableEvent.OnProgrammeEarnings
                .Single()
                .Periods
                .Single();

            failedPeriod.DataLockFailures
                .Should()
                .ContainSingle(failure =>
                    failure.DataLockError == DataLockErrorCode.DLOCK_12);

            nonPayableEvent.FundingPlatformType
                .Should()
                .Be(FundingPlatformType.DigitalApprenticeshipService);

            nonPayableEvent.ExternalEarningsId
                .Should()
                .Be(earningEvent.ExternalEarningsId);
        }

        private void SetupValidationResult(
            List<EarningPeriod> validPeriods,
            List<EarningPeriod> invalidPeriods)
        {
            validationMock
                .Setup(x => x.ValidatePeriods(
                    Ukprn,
                    Uln,
                    It.IsAny<List<PriceEpisode>>(),
                    It.IsAny<List<EarningPeriod>>(),
                    It.IsAny<TransactionType>(),
                    It.IsAny<List<ApprenticeshipModel>>(),
                    earningEvent.LearningAim,
                    AcademicYear))
                .Returns(() => (validPeriods, invalidPeriods));
        }

        private static GSLApprenticeshipEarningsEvent CreateTestEarningEvent(
            LearningAim learningAim)
        {
            var period = new EarningPeriod
            {
                Amount = 100m,
                Period = 1,
                PriceEpisodeIdentifier = "pe-1"
            };

            return new GSLApprenticeshipEarningsEvent
            {
                EventId = Guid.NewGuid(),
                ExternalEarningsId = Guid.NewGuid(),
                Ukprn = Ukprn,
                Learner = new Learner { Uln = Uln },
                CollectionYear = AcademicYear,
                LearningAim = learningAim,
                PriceEpisodes = new List<PriceEpisode>
                {
                    new PriceEpisode
                    {
                        Identifier = "pe-1",
                        EffectiveTotalNegotiatedPriceStartDate = DateTime.UtcNow
                    }
                },
                OnProgrammeEarnings = new List<OnProgrammeEarning>
                {
                    new OnProgrammeEarning
                    {
                        Periods = new List<EarningPeriod> { period }.AsReadOnly()
                    }
                },
                IncentiveEarnings = new List<IncentiveEarning>()
            };
        }
    }
}