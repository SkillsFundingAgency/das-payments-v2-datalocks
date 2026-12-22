using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using SFA.DAS.Payments.Application.Infrastructure.Logging;
using SFA.DAS.Payments.DataLocks.Application.Infrastructure.Messaging;
using SFA.DAS.Payments.DataLocks.Application.Services;
using SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;
using SFA.DAS.Payments.Model.Core.Incentives;

namespace SFA.DAS.Payments.DataLocks.Application.UnitTests.Services
{
    [TestFixture]
    public class ApprenticeshipHiringPaymentProcessorTests
    {
        private Mock<IPaymentLogger> logger;
        private Mock<IMapper> mapper;
        private Mock<IApprenticeshipEmploymentVerificationService> employmentVerificationService;
        private Mock<IEmploymentVerificationMessageSender> employmentVerificationRequestService;

        [SetUp]
        public void SetUp()
        {
            logger = new Mock<IPaymentLogger>();
            mapper = new Mock<IMapper>();
            employmentVerificationService = new Mock<IApprenticeshipEmploymentVerificationService>();
            employmentVerificationRequestService = new Mock<IEmploymentVerificationMessageSender>();

            employmentVerificationService
                .Setup(service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()))
                .Returns(Task.CompletedTask);

            employmentVerificationRequestService
                .Setup(sender => sender.Publish(It.IsAny<VerifyNotEmployed>()))
                .Returns(Task.CompletedTask);

            SetupMappedModel(isLevyPayer: false);
        }

        [Test]
        public async Task Process_WithNullEvent_ThrowsArgumentNullException()
        {
            Func<Task> action = () => CreateSut().Process(null);

            await action.Should().ThrowAsync<ArgumentNullException>();
        }

        [Test]
        public async Task Process_WithLevyPayer_DoesNotSaveOrPublish()
        {
            var createdEvent = CreateEvent(
                new DateTime(2026, 10, 1),
                new DateTime(2001, 10, 2));

            createdEvent.ApprenticeshipEmployerTypeOnApproval =
                SFA.DAS.CommitmentsV2.Types.ApprenticeshipEmployerType.Levy;

            await CreateSut().Process(createdEvent);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public async Task Process_WithMissingStartDateOrDateOfBirth_DoesNotSaveOrPublish(
            bool missingStartDate,
            bool missingDateOfBirth)
        {
            var createdEvent = CreateEvent(
                missingStartDate ? default : new DateTime(2026, 10, 1),
                missingDateOfBirth ? default : new DateTime(2001, 10, 2));

            await CreateSut().Process(createdEvent);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task Process_WithLearningStartDateBeforeEligibilityDate_DoesNotSaveOrPublish()
        {
            await CreateSut().Process(
                CreateEvent(new DateTime(2026, 9, 30), new DateTime(2001, 10, 2)));

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task Process_WithLearnerAge25OrOlder_DoesNotSaveOrPublish()
        {
            await CreateSut().Process(
                CreateEvent(new DateTime(2026, 10, 1), new DateTime(2001, 10, 1)));

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task Process_ForOctober1_CreatesPendingRecordAndRequestsVerification()
        {
            ApprenticeshipEmploymentVerificationModel pendingModel = null;

            employmentVerificationService
                .Setup(service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()))
                .Callback<ApprenticeshipEmploymentVerificationModel>(model => pendingModel = model)
                .Returns(Task.CompletedTask);

            await CreateSut().Process(
                CreateEvent(new DateTime(2026, 10, 1), new DateTime(2001, 10, 2)));

            pendingModel.Should().NotBeNull();
            pendingModel.ApprenticeshipId.Should().Be(123);
            pendingModel.PreEmploymentStatus.Should().Be((byte)EmploymentValidationStatus.Pending);
            pendingModel.PreEmploymentCorrelationId.Should().NotBeEmpty();
            pendingModel.FirstHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);
            pendingModel.FirstHiringGrantCorrelationId.Should().Be(pendingModel.PreEmploymentCorrelationId);
            pendingModel.SecondHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);
            pendingModel.SecondHiringGrantCorrelationId.Should().Be(pendingModel.PreEmploymentCorrelationId);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.ApprenticeshipId == 123 &&
                    message.ULN == 456789 &&
                    message.EmployerAccountIdentifier == 987 &&
                    message.StartDate == new DateTime(2026, 5, 1) &&
                    message.DurationInDays == 60 &&
                    message.Reference ==
                        "Apprenticeship Hiring Payment Eligibility Check - ApprenticeshipId:123")),
                Times.Once);
        }

        [Test]
        public async Task Process_ForOtherEligibleStartDate_Uses150DayLookback()
        {
            await CreateSut().Process(
                CreateEvent(new DateTime(2026, 10, 2), new DateTime(2001, 10, 3)));

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.ApprenticeshipId == 123 &&
                    message.ULN == 456789 &&
                    message.EmployerAccountIdentifier == 987 &&
                    message.StartDate == new DateTime(2026, 5, 5) &&
                    message.DurationInDays == 60)),
                Times.Once);
        }

        [TestCase(true, EmploymentValidationStatus.NotEmployed)]
        [TestCase(false, EmploymentValidationStatus.Employed)]
        public async Task Process_UpdatesStatusFromCompletionMessage(
            bool notEmployed,
            EmploymentValidationStatus expectedStatus)
        {
            var correlationId = Guid.NewGuid();

            employmentVerificationService
                .Setup(service => service.SetPreEmploymentStatus(correlationId, 123, expectedStatus))
                .ReturnsAsync(true);

            await CreateSut().ProcessCompleted(new VerifyNotEmployedCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = 123,
                NotEmployed = notEmployed
            });

            employmentVerificationService.Verify(
                service => service.SetPreEmploymentStatus(correlationId, 123, expectedStatus),
                Times.Once);
        }

        // TODO: verify if this has been implemented in another branch
        [TestCase(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.Employed, true)]
        [TestCase(EmploymentValidationStatus.Employed, EmploymentValidationStatus.Employed, false)]
        [TestCase(EmploymentValidationStatus.Pending, EmploymentValidationStatus.Employed, false)]
        [TestCase(EmploymentValidationStatus.NotChecked, EmploymentValidationStatus.Employed, false)]
        [TestCase(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.NotEmployed, false)]
        [TestCase(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.Pending, false)]
        [TestCase(EmploymentValidationStatus.NotEmployed, EmploymentValidationStatus.NotChecked, false)]
        public async Task FilterIneligibleFirstHiringPaymentEarnings_OnlyIncludesEarningsWhenBothChecksPass(
            EmploymentValidationStatus preEmploymentStatus,
            EmploymentValidationStatus firstHiringGrantStatus,
            bool expectedPayable)
        {
            const long apprenticeshipId = 123;
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(apprenticeshipId))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = apprenticeshipId,
                    PreEmploymentStatus = (byte)preEmploymentStatus,
                    FirstHiringGrantStatus = (byte)firstHiringGrantStatus
                });

            var hiringPayment = CreateIncentiveEarning(
                IncentiveEarningType.FirstEmployerHiringPayment,
                new EarningPeriod { ApprenticeshipId = apprenticeshipId, Amount = 100m });

            var result = await CreateSut().FilterIneligibleFirstHiringPaymentEarnings(new List<IncentiveEarning> { hiringPayment });

            result.Any(x => x.Type == IncentiveEarningType.FirstEmployerHiringPayment).Should().Be(expectedPayable);
        }

        // TODO: verify if this has been implemented in another branch
        [Test]
        public async Task FilterIneligibleFirstHiringPaymentEarnings_WithMissingRecordOrApprenticeshipId_ExcludesHiringPeriod()
        {
            const long apprenticeshipId = 123;
            var withoutRecord = CreateIncentiveEarning(
                IncentiveEarningType.FirstEmployerHiringPayment,
                new EarningPeriod { ApprenticeshipId = apprenticeshipId, Amount = 100m });
            var withoutApprenticeshipId = CreateIncentiveEarning(
                IncentiveEarningType.FirstEmployerHiringPayment,
                new EarningPeriod { ApprenticeshipId = null, Amount = 100m });
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(apprenticeshipId))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            var result = await CreateSut().FilterIneligibleFirstHiringPaymentEarnings(
                new List<IncentiveEarning> { withoutRecord, withoutApprenticeshipId });

            result.Should().BeEmpty();
        }

        // TODO: verify if this has been implemented in another branch
        [Test]
        public async Task FilterIneligibleFirstHiringPaymentEarnings_FiltersPeriodsIndependentlyAndPreservesOtherEarnings()
        {
            const long eligibleApprenticeshipId = 123;
            const long ineligibleApprenticeshipId = 456;
            var eligiblePeriod = new EarningPeriod { ApprenticeshipId = eligibleApprenticeshipId, Amount = 100m };
            var ineligiblePeriod = new EarningPeriod { ApprenticeshipId = ineligibleApprenticeshipId, Amount = 200m };
            var hiringPayment = CreateIncentiveEarning(
                IncentiveEarningType.FirstEmployerHiringPayment,
                eligiblePeriod,
                ineligiblePeriod);
            var otherIncentive = CreateIncentiveEarning(
                IncentiveEarningType.First16To18EmployerIncentive,
                new EarningPeriod { ApprenticeshipId = ineligibleApprenticeshipId, Amount = 300m });

            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(eligibleApprenticeshipId))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = eligibleApprenticeshipId,
                    PreEmploymentStatus = (byte)EmploymentValidationStatus.NotEmployed,
                    FirstHiringGrantStatus = (byte)EmploymentValidationStatus.Employed
                });
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(ineligibleApprenticeshipId))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = ineligibleApprenticeshipId,
                    PreEmploymentStatus = (byte)EmploymentValidationStatus.NotEmployed,
                    FirstHiringGrantStatus = (byte)EmploymentValidationStatus.Pending
                });

            var result = await CreateSut().FilterIneligibleFirstHiringPaymentEarnings(new List<IncentiveEarning>
            {
                hiringPayment,
                otherIncentive
            });

            result.Should().HaveCount(2);
            result.Single(x => x.Type == IncentiveEarningType.FirstEmployerHiringPayment)
                .Periods.Should().ContainSingle().Which.Should().BeSameAs(eligiblePeriod);
            result.Single(x => x.Type == IncentiveEarningType.First16To18EmployerIncentive)
                .Should().BeSameAs(otherIncentive);
            hiringPayment.Periods.Should().HaveCount(2);
            employmentVerificationService.Verify(service => service.GetByApprenticeshipId(eligibleApprenticeshipId), Times.Once);
            employmentVerificationService.Verify(service => service.GetByApprenticeshipId(ineligibleApprenticeshipId), Times.Once);
        }

        // TODO: verify if this has been implemented in another branch
        [Test]
        public async Task FilterIneligibleFirstHiringPaymentEarnings_WithoutHiringPayment_DoesNotReadVerificationRecords()
        {
            var otherIncentive = CreateIncentiveEarning(
                IncentiveEarningType.First16To18EmployerIncentive,
                new EarningPeriod { ApprenticeshipId = 123, Amount = 100m });

            var result = await CreateSut().FilterIneligibleFirstHiringPaymentEarnings(new List<IncentiveEarning> { otherIncentive });

            result.Should().ContainSingle().Which.Should().BeSameAs(otherIncentive);
            employmentVerificationService.Verify(service => service.GetByApprenticeshipId(It.IsAny<long>()), Times.Never);
        }

        [Test]
        public async Task Process_WhenRecordIsNotFound_CompletesWithoutRetrying()
        {
            var correlationId = Guid.NewGuid();

            employmentVerificationService
                .Setup(service => service.SetPreEmploymentStatus(
                    correlationId,
                    123,
                    EmploymentValidationStatus.NotEmployed))
                .ReturnsAsync(false);

            Func<Task> action = () => CreateSut().ProcessCompleted(new VerifyNotEmployedCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = 123,
                NotEmployed = true
            });

            await action.Should().NotThrowAsync();

            employmentVerificationService.Verify(
                service => service.SetPreEmploymentStatus(
                    correlationId,
                    123,
                    EmploymentValidationStatus.NotEmployed),
                Times.Once);
        }

        [Test]
        public async Task Process_WithNullMessage_ThrowsArgumentNullException()
        {
            Func<Task> action = () => CreateSut().Process(null);

            await action.Should().ThrowAsync<ArgumentNullException>();
        }

        [Test]
        public async Task ProcessCompleted_WithNullMessage_ThrowsArgumentNullException()
        {
            Func<Task> action = () => CreateSut().ProcessCompleted(null);

            await action.Should().ThrowAsync<ArgumentNullException>();
        }

        [Test]
        public async Task Process_WhenServiceThrows_RethrowsTheException()
        {
            var correlationId = Guid.NewGuid();
            var expectedException = new InvalidOperationException("Service failure");

            employmentVerificationService
                .Setup(service => service.SetPreEmploymentStatus(
                    correlationId,
                    123,
                    EmploymentValidationStatus.Employed))
                .ThrowsAsync(expectedException);

            Func<Task> action = () => CreateSut().ProcessCompleted(new VerifyNotEmployedCompleted
            {
                CorrelationId = correlationId,
                ApprenticeshipId = 123,
                NotEmployed = false
            });

            var exception = await action.Should().ThrowAsync<InvalidOperationException>();
            exception.Which.Message.Should().Be("Service failure");
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_With_No_Record_Saves_Pending_And_Publishes()
        {
            ApprenticeshipEmploymentVerificationModel savedModel = null;

            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            employmentVerificationService
                .Setup(service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()))
                .Callback<ApprenticeshipEmploymentVerificationModel>(model => savedModel = model)
                .Returns(Task.CompletedTask);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            savedModel.Should().NotBeNull();
            savedModel.ApprenticeshipId.Should().Be(123);
            savedModel.PreEmploymentStatus.Should().Be((byte)EmploymentValidationStatus.Pending);
            savedModel.PreEmploymentCorrelationId.Should().NotBeEmpty();
            savedModel.FirstHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);
            savedModel.SecondHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.CorrelationId == savedModel.PreEmploymentCorrelationId &&
                    message.ApprenticeshipId == 123 &&
                    message.ULN == 456789 &&
                    message.EmployerAccountIdentifier == 987 &&
                    message.StartDate == new DateTime(2026, 5, 5) &&
                    message.DurationInDays == 60 &&
                    message.Reference ==
                        "Apprenticeship Hiring Payment Eligibility Check - ApprenticeshipId:123")),
                Times.Once);
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_For_October_1_Uses_Special_Case_Start_Date()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 1), ApprenticeshipEmployerType.NonLevy, 20);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.StartDate == new DateTime(2026, 5, 1))),
                Times.Once);
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_For_Levy_Employer_Does_Nothing()
        {
            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.Levy, 20);

            VerifyNothingLookedUpSavedOrPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_For_Learning_Start_Before_October_2026_Does_Nothing()
        {
            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 9, 30), ApprenticeshipEmployerType.NonLevy, 20);

            VerifyNothingLookedUpSavedOrPublished();
        }

        [TestCase(25)]
        [TestCase(26)]
        public async Task RequestPreEmploymentCheckFromEarning_For_Learner_Aged_25_Or_Over_Does_Nothing(int age)
        {
            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, age);

            VerifyNothingLookedUpSavedOrPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_Without_Age_At_Start_Of_Learning_Does_Nothing()
        {
            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, null);

            VerifyNothingLookedUpSavedOrPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_For_Learner_Aged_24_Requests_The_Check()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 24);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message => message.ApprenticeshipId == 123)),
                Times.Once);
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_With_Not_Checked_Record_Resets_It_And_Publishes()
        {
            Guid? resetCorrelationId = null;

            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = 123,
                    PreEmploymentStatus = (byte)EmploymentValidationStatus.NotChecked
                });

            employmentVerificationService
                .Setup(service => service.ResetPreEmployment(123, It.IsAny<Guid>()))
                .Callback<long, Guid>((_, correlationId) => resetCorrelationId = correlationId)
                .ReturnsAsync(true);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            resetCorrelationId.Should().NotBeNull();
            resetCorrelationId.Should().NotBe(Guid.Empty);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.Is<VerifyNotEmployed>(message =>
                    message.CorrelationId == resetCorrelationId.Value &&
                    message.ApprenticeshipId == 123)),
                Times.Once);
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_When_Reset_Fails_Does_Not_Publish()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = 123,
                    PreEmploymentStatus = (byte)EmploymentValidationStatus.NotChecked
                });

            employmentVerificationService
                .Setup(service => service.ResetPreEmployment(123, It.IsAny<Guid>()))
                .ReturnsAsync(false);

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            VerifyNoVerificationRequestPublished();
        }

        [TestCase(EmploymentValidationStatus.Pending)]
        [TestCase(EmploymentValidationStatus.Employed)]
        [TestCase(EmploymentValidationStatus.NotEmployed)]
        public async Task RequestPreEmploymentCheckFromEarning_With_Already_Requested_Record_Does_Nothing(
            EmploymentValidationStatus status)
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync(new ApprenticeshipEmploymentVerificationModel
                {
                    ApprenticeshipId = 123,
                    PreEmploymentStatus = (byte)status
                });

            await CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            employmentVerificationService.Verify(
                service => service.ResetPreEmployment(It.IsAny<long>(), It.IsAny<Guid>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_When_Service_Throws_Rethrows_The_Exception()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ThrowsAsync(new InvalidOperationException("Service failure"));

            Func<Task> action = () => CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            var exception = await action.Should().ThrowAsync<InvalidOperationException>();
            exception.Which.Message.Should().Be("Service failure");
            VerifyNoVerificationRequestPublished();
        }

        [Test]
        public async Task RequestPreEmploymentCheckFromEarning_When_Publish_Throws_Rethrows_The_Exception()
        {
            employmentVerificationService
                .Setup(service => service.GetByApprenticeshipId(123))
                .ReturnsAsync((ApprenticeshipEmploymentVerificationModel)null);

            employmentVerificationRequestService
                .Setup(sender => sender.Publish(It.IsAny<VerifyNotEmployed>()))
                .ThrowsAsync(new InvalidOperationException("Publish failure"));

            Func<Task> action = () => CreateSut().RequestPreEmploymentCheckFromEarning(123, 456789, 987, new DateTime(2026, 10, 2), ApprenticeshipEmployerType.NonLevy, 20);

            await action.Should().ThrowAsync<InvalidOperationException>();
        }

        private ApprenticeshipHiringPaymentProcessor CreateSut()
        {
            return new ApprenticeshipHiringPaymentProcessor(
                logger.Object,
                employmentVerificationRequestService.Object,
                employmentVerificationService.Object);
        }

        private static IncentiveEarning CreateIncentiveEarning(IncentiveEarningType type, params EarningPeriod[] periods)
        {
            return new IncentiveEarning
            {
                Type = type,
                Periods = periods.ToList().AsReadOnly()
            };
        }

        private void SetupMappedModel(bool isLevyPayer)
        {
            mapper
                .Setup(instance => instance.Map<ApprenticeshipModel>(It.IsAny<object>()))
                .Returns(new ApprenticeshipModel
                {
                    IsLevyPayer = isLevyPayer,
                    Uln = 456789
                });
        }

        private static ApprenticeshipCreatedEvent CreateEvent(DateTime startDate, DateTime dateOfBirth)
        {
            return new ApprenticeshipCreatedEvent
            {
                AccountId = 987,
                ApprenticeshipId = 123,
                Uln = "456789",
                StartDate = startDate,
                DateOfBirth = dateOfBirth
            };
        }

        private void VerifyNothingLookedUpSavedOrPublished()
        {
            employmentVerificationService.Verify(
                service => service.GetByApprenticeshipId(It.IsAny<long>()),
                Times.Never);

            employmentVerificationService.Verify(
                service => service.Save(It.IsAny<ApprenticeshipEmploymentVerificationModel>()),
                Times.Never);

            employmentVerificationService.Verify(
                service => service.ResetPreEmployment(It.IsAny<long>(), It.IsAny<Guid>()),
                Times.Never);

            VerifyNoVerificationRequestPublished();
        }

        private void VerifyNoVerificationRequestPublished()
        {
            employmentVerificationRequestService.Verify(
                sender => sender.Publish(It.IsAny<VerifyNotEmployed>()),
                Times.Never);
        }
    }
}