@hiring_earning @first_hiring_payment_validation
Feature: Validate employment checks for the first hiring payment

Scenario: Both employment checks pass
Given a new apprenticeship has been approved
And the apprenticeship is set up to receive earnings
And the recorded employment statuses are "Not Employed" for pre-employment and "Employed" for the first instalment
When the payments service receives the Earning Events earning containing a first hiring payment
Then a payable earnings event is published with the first hiring payment

Scenario Outline: At least one employment check has not passed
Given a new apprenticeship has been approved
And the apprenticeship is set up to receive earnings
And the recorded employment statuses are "<preEmployment>" for pre-employment and "<firstInstalment>" for the first instalment
When the payments service receives the Earning Events earning containing a first hiring payment
Then a payable earnings event is published without the first hiring payment

Examples:
| preEmployment | firstInstalment |
| Not Checked   | Employed        |
| Pending       | Employed        |
| Employed      | Employed        |
| Failed        | Employed        |
| Not Employed  | Not Checked     |
| Not Employed  | Pending         |
| Not Employed  | Not Employed    |
| Not Employed  | Failed          |
| Failed        | Failed          |

Scenario: No employment verification record exists
Given a new apprenticeship has been approved
And the apprenticeship is set up to receive earnings
And the apprenticeship has no pre-employment check record
When the payments service receives the Earning Events earning containing a first hiring payment
Then a payable earnings event is published without the first hiring payment
