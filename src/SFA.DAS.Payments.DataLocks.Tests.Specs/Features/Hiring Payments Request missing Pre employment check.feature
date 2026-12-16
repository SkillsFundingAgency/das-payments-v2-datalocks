@hiring_earning
Feature: PV2-4422 Hiring Payments: Request a missing pre-employment check

As the payments service
We need to request an employment check when earnings with a hiring payment are processed and no check has been requested
So that we can ensure that the apprentice is eligible for the employer hiring payments

Scenario: Hiring earning received and no pre-employment check record exists
Given a new apprenticeship has been approved
And the learning start date is on 2 Oct 2026
And the apprenticeship is set up to receive earnings
And the apprenticeship has no pre-employment check record
When the payments service receives the Earning Events earning containing a first hiring payment
Then the payments service creates and publishes a VerifyNotEmployed request with the following details mapped from the incoming message
| Outgoing VerifyNotEmployed command | Maps from incoming ApprenticeshipCreatedEvent |
| ULN                                | Uln                                           |
| ApprenticeshipId                   | ApprenticeshipId                              |
| EmployerAccountIdentifier          | AccountId                                     |
| StartDate                          | Learning Start date - 150 days                |
| DurationInDays                     | 60                                            |
And the payments service stores the request details with a status of "Pending"


Scenario: Hiring earning received and the pre-employment check record is Not checked
Given a new apprenticeship has been approved
And the learning start date is on 2 Oct 2026
And the apprenticeship is set up to receive earnings
And the apprenticeship has a pre-employment check record with status "NotChecked"
When the payments service receives the Earning Events earning containing a first hiring payment
Then the payments service creates and publishes a VerifyNotEmployed request with the following details mapped from the incoming message
| Outgoing VerifyNotEmployed command | Maps from incoming ApprenticeshipCreatedEvent |
| ULN                                | Uln                                           |
| ApprenticeshipId                   | ApprenticeshipId                              |
| EmployerAccountIdentifier          | AccountId                                     |
| StartDate                          | Learning Start date - 150 days                |
| DurationInDays                     | 60                                            |
And the payments service stores the request details with a status of "Pending"


Scenario: Hiring earning received for a levy employer and no pre-employment check record exists
Given a new apprenticeship has been approved
And the employer is levy
And the learning start date is on 2 Oct 2026
And the apprenticeship is set up to receive earnings
And the apprenticeship has no pre-employment check record
When the payments service receives the Earning Events earning containing a first hiring payment
Then the payments service does not request a pre-employment check


Scenario: Second hiring earning received and no pre-employment check record exists
Given a new apprenticeship has been approved
And the learning start date is on 2 Oct 2026
And the apprenticeship is set up to receive earnings
And the apprenticeship has no pre-employment check record
When the payments service receives the Earning Events earning containing a second hiring payment
Then the payments service creates and publishes a VerifyNotEmployed request with the following details mapped from the incoming message
| Outgoing VerifyNotEmployed command | Maps from incoming ApprenticeshipCreatedEvent |
| ULN                                | Uln                                           |
| ApprenticeshipId                   | ApprenticeshipId                              |
| EmployerAccountIdentifier          | AccountId                                     |
| StartDate                          | Learning Start date - 150 days                |
| DurationInDays                     | 60                                            |
And the payments service stores the request details with a status of "Pending"
