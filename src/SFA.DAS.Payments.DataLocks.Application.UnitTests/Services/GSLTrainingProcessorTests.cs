using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using AutoMapper;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using SFA.DAS.Payments.Application.Infrastructure.Logging;
using SFA.DAS.Payments.DataLocks.Application.Infrastructure.Messaging;
using SFA.DAS.Payments.DataLocks.Application.Mapping;
using SFA.DAS.Payments.DataLocks.Application.Services;
using SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.EarningEvents.Messages.Events;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;
using SFA.DAS.Payments.Model.Core.Incentives;
using SFA.DAS.Payments.Model.Core.OnProgramme;

namespace SFA.DAS.Payments.DataLocks.Application.UnitTests.Services
{
    [TestFixture]
    public class GSLTrainingProcessorTests
    {
        [OneTimeSetUp]
        public void Initialise()
        {
            var configuration = new MapperConfiguration(cfg => { cfg.AddProfile<DataLocksProfile>(); });
            configuration.AssertConfigurationIsValid();
            mapper = configuration.CreateMapper();
            aim = new LearningAim();
        }

        [SetUp]
        public void Setup()
        {
            verificationService = new Mock<IApprenticeshipEmploymentVerificationService>();

            earningEvent = CreateTestEarningEvent(1, 100m, aim);
            earningEvent.LearningAim = aim;
        }

        private Mock<IApprenticeshipEmploymentVerificationService> verificationService;
        private IMapper mapper;
        private GSLApprenticeshipEarningsEvent earningEvent;
        private const long Uln = 123;
        private const int AcademicYear = 1819;
        private LearningAim aim;
        private const long Ukprn = 123;

        [Test]
        public async Task Returns_All_Earnings_As_Payable_If_Nothing_Is_Withheld()
        {
            var dataLockEvents = await CreateProcessor().Process(earningEvent, default);

            var payableEvent = dataLockEvents.Should().ContainSingle().Which.Should().BeOfType<PayableEarningEvent>().Subject;
            payableEvent.OnProgrammeEarnings.Should().BeEquivalentTo(earningEvent.OnProgrammeEarnings);
            payableEvent.IncentiveEarnings.Should().BeEquivalentTo(earningEvent.IncentiveEarnings);
        }

        [Test]
        public async Task Returns_Payable_Event_When_No_Incentive_Earnings_Are_Supplied()
        {
            earningEvent.IncentiveEarnings = null;

            var dataLockEvents = await CreateProcessor().Process(earningEvent, default);

            var payableEvent = dataLockEvents.Should().ContainSingle().Which.Should().BeOfType<PayableEarningEvent>().Subject;
            payableEvent.IncentiveEarnings.Should().BeEmpty();
            payableEvent.OnProgrammeEarnings.Should().BeEquivalentTo(earningEvent.OnProgrammeEarnings);
        }

        [TestCase(EmploymentValidationStatus.NotEmployed, true)]
        [TestCase(EmploymentValidationStatus.Employed, false)]
        public async Task FirstHiringPaymentInGslPayableEventDependsOnEmploymentStatus(
            EmploymentValidationStatus preEmploymentStatus, bool includeHiringPayment)
        {
            const long apprenticeshipId = 123;
            var otherIncentive = new IncentiveEarning
            {
                Type = IncentiveEarningType.First16To18EmployerIncentive,
                Periods = new ReadOnlyCollection<EarningPeriod>(new List<EarningPeriod>
                {
                    new EarningPeriod { Amount = 50m, Period = 1 }
                })
            };
            var hiringPayment = new IncentiveEarning
            {
                Type = IncentiveEarningType.FirstEmployerHiringPayment,
                Periods = new ReadOnlyCollection<EarningPeriod>(new List<EarningPeriod>
                {
                    new EarningPeriod { ApprenticeshipId = apprenticeshipId, Amount = 100m, Period = 1 }
                })
            };
            earningEvent.IncentiveEarnings = new List<IncentiveEarning> { hiringPayment, otherIncentive };
            verificationService.Setup(x => x.GetByApprenticeshipId(apprenticeshipId))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = apprenticeshipId,
                    PreEmploymentStatus = (byte)preEmploymentStatus,
                    FirstHiringGrantStatus = (byte)EmploymentValidationStatus.Employed
                });
            var expectedIncentives = includeHiringPayment ? new[] { hiringPayment, otherIncentive } : new[] { otherIncentive };

            var dataLockEvents = await CreateProcessor().Process(earningEvent, default);

            var payableEvent = dataLockEvents.Should().ContainSingle().Which.Should().BeOfType<PayableEarningEvent>().Subject;
            payableEvent.IncentiveEarnings.Should().BeEquivalentTo(expectedIncentives);
            payableEvent.OnProgrammeEarnings.Should().BeEquivalentTo(earningEvent.OnProgrammeEarnings);
        }

        private GSLTrainingProcessor CreateProcessor()
        {
            var logger = Mock.Of<IPaymentLogger>();
            var hiringPaymentProcessor = new ApprenticeshipHiringPaymentProcessor(
                logger, Mock.Of<IEmploymentVerificationMessageSender>(), verificationService.Object);
            return new GSLTrainingProcessor(mapper, logger, hiringPaymentProcessor);
        }

        private GSLApprenticeshipEarningsEvent CreateTestEarningEvent(byte periodsToCreate,
                    decimal earningPeriodAmount, LearningAim testAim)
        {
            var testEarningEvent = new GSLApprenticeshipEarningsEvent
            {
                Learner = new Learner { Uln = Uln },
                PriceEpisodes = new List<PriceEpisode>(),
                CollectionYear = AcademicYear,
                Ukprn = Ukprn
            };

            testEarningEvent.OnProgrammeEarnings = new List<OnProgrammeEarning>
            {
                new OnProgrammeEarning
                {
                    Periods = new ReadOnlyCollection<EarningPeriod>(GenerateEarningPeriod(periodsToCreate,
                        earningPeriodAmount, testEarningEvent))
                }
            };

            testEarningEvent.IncentiveEarnings = new List<IncentiveEarning>
            {
                new IncentiveEarning
                {
                    Periods = new ReadOnlyCollection<EarningPeriod>(GenerateEarningPeriod(periodsToCreate,
                        earningPeriodAmount, testEarningEvent))
                }
            };

            testEarningEvent.LearningAim = testAim;

            return testEarningEvent;
        }


        private static List<EarningPeriod> GenerateEarningPeriod(byte periodsToCreate, decimal earningPeriodAmount,
            GSLApprenticeshipEarningsEvent testEarningEvent)
        {
            var earningPeriods = new List<EarningPeriod>();

            for (byte i = 1; i <= periodsToCreate; i++)
            {
                testEarningEvent.PriceEpisodes.Add(new PriceEpisode
                {
                    EffectiveTotalNegotiatedPriceStartDate = DateTime.UtcNow.AddDays(1),
                    Identifier = $"pe-{i}"
                });

                earningPeriods.Add(new EarningPeriod
                {
                    Amount = earningPeriodAmount,
                    Period = i,
                    PriceEpisodeIdentifier = $"pe-{i}"
                });
            }

            return earningPeriods;
        }

        private static List<EarningPeriod> GenerateEarningPeriod(byte periodsToCreate, decimal earningPeriodAmount,
            Act1FunctionalSkillEarningsEvent testEarningEvent)
        {
            var earningPeriods = new List<EarningPeriod>();

            for (byte i = 1; i <= periodsToCreate; i++)
            {
                testEarningEvent.PriceEpisodes.Add(new PriceEpisode
                {
                    EffectiveTotalNegotiatedPriceStartDate = DateTime.UtcNow.AddDays(1),
                    Identifier = $"pe-{i}"
                });

                earningPeriods.Add(new EarningPeriod
                {
                    Amount = earningPeriodAmount,
                    Period = i,
                    PriceEpisodeIdentifier = $"pe-{i}"
                });
            }

            return earningPeriods;
        }
    }
}