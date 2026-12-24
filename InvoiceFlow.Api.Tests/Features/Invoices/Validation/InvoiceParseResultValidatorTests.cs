using InvoiceFlow.Api.Features.Invoices.ImportInvoicesFromFolder;
using InvoiceFlow.Api.Features.Invoices.UploadInvoice;

namespace InvoiceFlow.Api.Tests.Features.Invoices.Validation;

public sealed class InvoiceParseResultValidatorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("€")]
    [InlineData("978")]
    [InlineData("E1R")]
    [InlineData("E U R")]
    [InlineData("\u0415UR")]
    [InlineData("EUROPEAN CURRENCY UNIT")]
    public void Validate_ShouldReportCurrencyOnce_WhenCurrencyIsNotValid(string? currency)
    {
        var parseResult = new InvoiceParseResult
        {
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = currency!
        };

        var missingFields = new InvoiceParseResultValidator().Validate(parseResult);

        Assert.Equal(["Currency"], missingFields);
    }

    [Theory]
    [InlineData("EUR")]
    [InlineData("eur")]
    [InlineData(" Gbp ")]
    public void Validate_ShouldNotReportCurrency_AndKeepValue_WhenCurrencyIsValid(string currency)
    {
        var parseResult = new InvoiceParseResult
        {
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = currency
        };

        var missingFields = new InvoiceParseResultValidator().Validate(parseResult);

        Assert.Empty(missingFields);
        Assert.Equal(currency, parseResult.Currency);
    }

    [Fact]
    public void Validate_ShouldKeepFieldOrder_WhenAllFieldsAreInvalid()
    {
        var parseResult = new InvoiceParseResult
        {
            SupplierName = "",
            InvoiceNumber = "",
            InvoiceDate = null,
            TotalAmount = null,
            Currency = "Euro"
        };

        var missingFields = new InvoiceParseResultValidator().Validate(parseResult);

        Assert.Equal(["SupplierName", "InvoiceNumber", "InvoiceDate", "TotalAmount", "Currency"], missingFields);
    }
}
