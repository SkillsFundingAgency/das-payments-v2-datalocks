using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestPlatform.CommunicationUtilities;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.CommitmentsV2.Types;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;
using SFA.DAS.Payments.EarningEvents.Messages.Events;
using SFA.DAS.Payments.Messages.Common.Events;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;
using SFA.DAS.Payments.Model.Core.Incentives;
using SFA.DAS.Payments.Model.Core.OnProgramme;
using System.Collections.ObjectModel;
using System.Data.SqlTypes;
using System.Globalization;
using UUIDNext;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public sealed class GSLApprenticeshipPauseResumeSteps
    {
        private readonly ScenarioContext scenarioContext;
        private readonly TestSession testSession;

        public GSLApprenticeshipPauseResumeSteps(
            ScenarioContext scenarioContext,
            TestSession testSession)
        {
            this.scenarioContext = scenarioContext;
            this.testSession = testSession;
        }

        [BeforeScenario]
        public void BeforeScenario()
        {
        }

        [AfterScenario]
        public void CleanUpEmploymentVerification()
        {
        }

        [Given("GSL Apprenticeship earnings are received from the AS Earnings Calc")]
        public void GivenGSLApprenticeshipEarningsAreReceivedFromTheASEarningsCalcAsync()
        {
            var earningsEvent = CreateGSLApprenticeshipEarningsEvent();
            scenarioContext.Set(earningsEvent, "GSLApprenticeshipEarningsEvent");
        }

        [When("the earnings are processed")]
        public async Task WhenTheEarningsAreProcessedAsync()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>("GSLApprenticeshipEarningsEvent");
            await testSession.DASMessageContext.Send(earningsEvent);
        }

        [Then("they are passed through the Payments Data-Locks Service for validation")]
        public async Task ThenTheyArePassedThroughThePaymentsData_LocksServiceForValidationAsync()
        {
            var earningsEvent = scenarioContext
                .Get<GSLApprenticeshipEarningsEvent>("GSLApprenticeshipEarningsEvent");

            await testSession.WaitForIt(
                () => EarningFailedDataLockMatchingHandler.ReceivedEvents.Any(
                    receivedEvent => receivedEvent.EarningEventId == earningsEvent.EventId),
                $"No Data-Locks output was published for earning event {earningsEvent.EventId}.");
        }

        [Then("they are processed using the existing Data-Locks validation flow")]
        public void ThenTheyAreProcessedUsingTheExistingData_LocksValidationFlow()
        {
            var earningsEvent = scenarioContext
                .Get<GSLApprenticeshipEarningsEvent>("GSLApprenticeshipEarningsEvent");

            var failedEvent = EarningFailedDataLockMatchingHandler.ReceivedEvents
                .Single(receivedEvent => receivedEvent.EarningEventId == earningsEvent.EventId);

            failedEvent.OnProgrammeEarnings.Should().NotBeNullOrEmpty();

            var periods = failedEvent.OnProgrammeEarnings
                .SelectMany(earning => earning.Periods)
                .ToList();

            periods.Should().NotBeEmpty();
            periods.Should().OnlyContain(period => period.DataLockFailures != null
                          && period.DataLockFailures.Any());
        }

        private GSLApprenticeshipEarningsEvent CreateGSLApprenticeshipEarningsEvent()
        {
            var startDate = new DateTime(2026, 8, 1);
            var priceEpisodeIdentifier = "25-1-01/08/2026";

            return new GSLApprenticeshipEarningsEvent
            {
                EventTime = DateTimeOffset.UtcNow,
                EventId = Guid.NewGuid(),
                ExternalEarningsId = Guid.NewGuid(),
                Ukprn = 10012345,
                ContractType = ContractType.Act1,
                FundingPlatformType = FundingPlatformType.DigitalApprenticeshipService,
                IlrSubmissionDateTime = SqlDateTime.MinValue.Value,
                StartDate = startDate,
                AgeAtStartOfLearning = 25,
                AgreementId = "AGR-001",

                Learner = new Learner
                {
                    ReferenceNumber = "LEARNER-001",
                    Uln = 1234567890
                },

                LearningAim = new LearningAim
                {
                    Reference = "ST0001",
                    ProgrammeType = 25,
                    StandardCode = 1,
                    CourseCode = "1",
                    FrameworkCode = 0,
                    PathwayCode = 0,
                    FundingLineType = "19+ Apprenticeship (Employer on App Service)",
                    SequenceNumber = 0,
                    StartDate = startDate,
                    LearningType = Payments.Model.Core.Entities.LearningType.Apprenticeship,
                },

                CollectionPeriod = new CollectionPeriod
                {
                    AcademicYear = 2627,
                    Period = 1
                },

                PriceEpisodes = new List<Payments.Model.Core.PriceEpisode>
                {
                    new Payments.Model.Core.PriceEpisode
                    {
                        Identifier = priceEpisodeIdentifier,
                        AgreedPrice = 12000m,
                        StartDate = startDate,
                        EffectiveTotalNegotiatedPriceStartDate = startDate,
                        CourseStartDate = startDate,
                        PlannedEndDate = new DateTime(2027, 7, 31),
                        ActualEndDate = null,
                        NumberOfInstalments = 12,
                        InstalmentAmount = 800m,
                        CompletionAmount = 2400m,
                        Completed = false,
                        FundingLineType = "19+ Apprenticeship (Employer on App Service)"
                    }
                },

                OnProgrammeEarnings = new List<OnProgrammeEarning>
                {
                    new OnProgrammeEarning
                    {
                        Type = OnProgrammeEarningType.Learning,
                        Periods = new ReadOnlyCollection<EarningPeriod>(
                        new List<EarningPeriod>
                        {
                            new EarningPeriod
                            {
                                PriceEpisodeIdentifier = priceEpisodeIdentifier,
                                Period = 1,
                                Amount = 800m,
                                AccountId = 12345,
                                ApprenticeshipId = 67890,
                                ApprenticeshipEmployerType =  Payments.Model.Core.Entities.ApprenticeshipEmployerType.Levy,
                                SfaContributionPercentage = 0.75m,
                                TransferSenderAccountId = null
                            }
                        })
                    },

                    new OnProgrammeEarning
                    {
                        Type = OnProgrammeEarningType.Completion,
                        Periods = new ReadOnlyCollection<EarningPeriod>(
                        new List<EarningPeriod>
                        {
                            new EarningPeriod
                            {
                                PriceEpisodeIdentifier = priceEpisodeIdentifier,
                                Period = 12,
                                Amount = 2400m,
                                AccountId = 12345,
                                ApprenticeshipId = 67890,
                                ApprenticeshipEmployerType = Payments.Model.Core.Entities.ApprenticeshipEmployerType.Levy,
                                SfaContributionPercentage = 0.75m,
                                TransferSenderAccountId = null
                            }
                        })
                    }
                },

                IncentiveEarnings = new List<IncentiveEarning>
                {
                    new IncentiveEarning
                    {
                        Type = IncentiveEarningType.First16To18EmployerIncentive,
                        Periods = new ReadOnlyCollection<EarningPeriod>(
                        new List<EarningPeriod>
                        {
                            new EarningPeriod
                            {
                                PriceEpisodeIdentifier = priceEpisodeIdentifier,
                                Period = 1,
                                Amount = 500m,
                                AccountId = 12345,
                                ApprenticeshipId = 67890,
                                ApprenticeshipEmployerType = Payments.Model.Core.Entities.ApprenticeshipEmployerType.Levy,
                                SfaContributionPercentage = 0.75m,
                                TransferSenderAccountId = null
                            }
                        })
                    }
                }
            };
        }
    }
}