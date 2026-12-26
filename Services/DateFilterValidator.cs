using System;

namespace PrintTrack.Services
{
    public sealed class DateFilterValidationResult
    {
        public bool IsValid =>
            string.IsNullOrEmpty(StartDateError) &&
            string.IsNullOrEmpty(EndDateError) &&
            string.IsNullOrEmpty(GeneralError);

        public string? StartDateError { get; set; }
        public string? EndDateError { get; set; }
        public string? GeneralError { get; set; }

        public string GetCombinedMessage()
        {
            var parts = new[] { StartDateError, EndDateError, GeneralError };
            return string.Join(" ", Array.FindAll(parts, p => !string.IsNullOrWhiteSpace(p)));
        }
    }

    public static class DateFilterValidator
    {
        public static DateFilterValidationResult Validate(
            DateTime? startDate,
            DateTime? endDate,
            bool hasOtherFilterSelected = false,
            bool requireAtLeastOneFilter = false,
            bool requireBothDates = false)
        {
            var result = new DateFilterValidationResult();
            var today = DateTime.Today;

            if (requireBothDates && !startDate.HasValue && !endDate.HasValue)
            {
                result.StartDateError = "Please select a Start Date.";
                result.EndDateError = "Please select an End Date.";
                return result;
            }

            if (startDate.HasValue && !endDate.HasValue)
            {
                result.EndDateError = "Please select an End Date.";
            }
            else if (!startDate.HasValue && endDate.HasValue)
            {
                result.StartDateError = "Please select a Start Date.";
            }

            if (startDate.HasValue && startDate.Value.Date > today)
            {
                result.StartDateError = "Start Date cannot be in the future.";
            }

            if (endDate.HasValue && endDate.Value.Date > today)
            {
                result.EndDateError = "End Date cannot be in the future.";
            }

            if (startDate.HasValue && endDate.HasValue && endDate.Value.Date < startDate.Value.Date)
            {
                result.EndDateError = "End Date cannot be earlier than Start Date.";
            }

            if (result.IsValid && requireAtLeastOneFilter && !startDate.HasValue && !endDate.HasValue && !hasOtherFilterSelected)
            {
                result.GeneralError = "Please select at least one filter.";
            }

            return result;
        }
    }
}
