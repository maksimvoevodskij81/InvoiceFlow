using InvoiceFlow.Api.Contracts;
using InvoiceFlow.Api.Controllers;
using InvoiceFlow.Api.Features.Invoices;
using InvoiceFlow.Api.Features.Invoices.GetInvoiceDetails;
using InvoiceFlow.Api.Features.Invoices.GetInvoiceStatus;
using InvoiceFlow.Api.Features.Invoices.ImportInvoicesFromFolder;
using InvoiceFlow.Api.Features.Invoices.RetryExtraction;
using InvoiceFlow.Api.Features.Invoices.Review;
using InvoiceFlow.Api.Features.Invoices.UploadInvoice;
using InvoiceFlow.Api.Features.Suppliers.Matching;
using InvoiceFlow.Api.Infrastructure;
using InvoiceFlow.Api.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace InvoiceFlow.Api.Tests.Controllers;

public sealed class InvoicesControllerTests
{
    [Fact]
    public async Task ImportFromFolder_ShouldReturnBadRequest_WhenFolderPathIsEmpty()
    {
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(), 
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var request = new ImportInvoicesFromFolderRequest
        {
            FolderPath = string.Empty
        };

        var result = await controller.ImportFromFolder(request, CancellationToken.None);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);

        Assert.Equal("FolderPath is required.", badRequestResult.Value);
    }

    [Fact]
    public async Task ImportFromFolder_ShouldReturnNotFound_WhenFolderHasNoSupportedFiles()
    {
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var folderPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        Directory.CreateDirectory(folderPath);
        File.WriteAllText(Path.Combine(folderPath, "notes.txt"), "test");

        try
        {
            var request = new ImportInvoicesFromFolderRequest
            {
                FolderPath = folderPath
            };

            var result = await controller.ImportFromFolder(request, CancellationToken.None);

            Assert.IsType<NotFoundResult>(result.Result);
        }
        finally
        {
            Directory.Delete(folderPath, true);
        }
    }

    [Fact]
    public async Task Upload_ShouldReturnBadRequest_WhenFileIsMissing()
    {
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(), 
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var request = new UploadInvoiceRequest
        {
            File = default!
        };

        var result = await controller.Upload(request, CancellationToken.None);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);

        Assert.Equal("File is required.", badRequestResult.Value);
    }

    [Fact]
    public async Task Upload_ShouldReturnBadRequest_WhenFileTypeIsNotSupported()
    {
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(), 
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        await using var stream = new MemoryStream(new byte[] { 1, 2, 3 });

        var formFile = new FormFile(stream, 0, stream.Length, "file", "invoice.docx");

        var request = new UploadInvoiceRequest
        {
            File = formFile
        };

        var result = await controller.Upload(request, CancellationToken.None);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);

        Assert.Equal("Only PDF, JPG, JPEG, PNG, TIF, and TIFF files are allowed.", badRequestResult.Value);
    }

    [Fact]
    public async Task Upload_ShouldReturnBadRequest_WhenFileIsTooLarge()
    {
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(), 
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var buffer = new byte[(10 * 1024 * 1024) + 1];
        await using var stream = new MemoryStream(buffer);

        var formFile = new FormFile(stream, 0, stream.Length, "file", "invoice.pdf");

        var request = new UploadInvoiceRequest
        {
            File = formFile
        };

        var result = await controller.Upload(request, CancellationToken.None);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result.Result);

        Assert.Equal("File size must not exceed 10 MB.", badRequestResult.Value);
    }

    [Fact]
    public async Task Upload_ShouldDelegateToUploadService_AndReturnAcceptedResponse()
    {
        var uploadService = new FakeInvoiceUploadService
        {
            Response = new UploadInvoiceAcceptedResponse
            {
                InvoiceId = "123",
                Status = InvoiceStatuses.Parsed,
                Message = "Invoice parsed successfully."
            }
        };

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            uploadService,
            new FakeUploadedInvoiceStore(), 
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        await using var stream = new MemoryStream(new byte[] { 1, 2, 3, 4 });
        var formFile = new FormFile(stream, 0, stream.Length, "file", "invoice.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf"
        };

        var request = new UploadInvoiceRequest
        {
            File = formFile
        };

        var result = await controller.Upload(request, CancellationToken.None);

        var acceptedResult = Assert.IsType<AcceptedResult>(result.Result);
        var response = Assert.IsType<UploadInvoiceAcceptedResponse>(acceptedResult.Value);

        Assert.Equal("123", response.InvoiceId);
        Assert.Equal(InvoiceStatuses.Parsed, response.Status);
        Assert.Equal("Invoice parsed successfully.", response.Message);
        Assert.Equal(1, uploadService.CallsCount);
        Assert.Same(formFile, uploadService.LastFile);
    }

    [Fact]
    public async Task GetStatus_ShouldReturnProcessingResponse()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.Processing,
            Message = "Invoice is still being processed.",
            CreatedAtUtc = DateTime.UtcNow,
            FileHash = "test-hash-123"
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore, 
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetStatus("123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceStatusResponse>(okResult.Value);

        Assert.Equal("123", response.InvoiceId);
        Assert.Equal(InvoiceStatuses.Processing, response.Status);
        Assert.Equal("Invoice is still being processed.", response.Message);
        Assert.NotNull(response.ReviewSummary);
        Assert.False(response.ReviewSummary.RequiresReview);
        Assert.False(response.ReviewSummary.CanCreateSupplier);
        Assert.False(response.ReviewSummary.HasNewBankDetails);
        Assert.Empty(response.ReviewSummary.Reasons);
        Assert.Equal("Invoice is still being processed.", response.ReviewSummary.CurrentDecisionMessage);
    }

    [Fact]
    public async Task GetStatus_ShouldReturnExtractionMetadata()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "extraction-status-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.Parsed,
            Message = "Invoice parsed successfully.",
            CreatedAtUtc = DateTime.UtcNow,
            FileHash = "test-hash-123",
            ExtractionModel = "FakeParser",
            ExtractionCompletedAtUtc = DateTime.UtcNow,
            RawExtractionJson = null,
            ExtractionWarnings = new() { "Field confidence low" },
            ExtractionError = null
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetStatus("extraction-status-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceStatusResponse>(okResult.Value);

        Assert.Equal("FakeParser", response.ExtractionModel);
        Assert.NotNull(response.ExtractionCompletedAtUtc);
        Assert.Null(response.RawExtractionJson);
        Assert.Equal(new[] { "Field confidence low" }, response.ExtractionWarnings);
        Assert.Null(response.ExtractionError);
    }

    [Fact]
    public async Task GetStatus_ShouldIncludeReviewSummary_WhenInvoiceHasReviewData()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "review-status-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.Parsed,
            Message = "Invoice parsed successfully.",
            CreatedAtUtc = DateTime.UtcNow,
            ReviewedAtUtc = DateTime.UtcNow,
            ReviewDecision = ReviewDecisions.Rejected,
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = "EUR",
            IsSupplierMatched = false,
            RequiresSupplierReview = true,
            SupplierMatchedBy = "Name",
            InternalSupplierId = null,
            ExactSupplierId = null,
            SupplierMatchMessage = "Review required.",
            FileHash = "test-hash-123",
            CanCreateSupplier = true,
            HasNewBankDetails = true,
            MatchReasons = new() { "Reason1", "Reason2" }
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetStatus("review-status-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceStatusResponse>(okResult.Value);

        Assert.NotNull(response.ReviewSummary);
        Assert.True(response.ReviewSummary.RequiresReview);
        Assert.True(response.ReviewSummary.CanCreateSupplier);
        Assert.True(response.ReviewSummary.HasNewBankDetails);
        Assert.Equal(new[] { "Reason1", "Reason2" }, response.ReviewSummary.Reasons);
        Assert.Equal(ReviewDecisions.Rejected, response.ReviewSummary.ReviewDecision);
        Assert.NotNull(response.ReviewSummary.ReviewedAtUtc);
        Assert.Equal("Invoice parsed successfully.", response.ReviewSummary.CurrentDecisionMessage);
    }

    [Fact]
    public async Task GetStatus_ShouldReturnReviewComment()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "review-comment-status-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.Parsed,
            Message = "Invoice parsed successfully.",
            CreatedAtUtc = DateTime.UtcNow,
            ReviewedAtUtc = DateTime.UtcNow,
            ReviewDecision = ReviewDecisions.Approved,
            ReviewComment = "Looks good.",
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = "EUR",
            IsSupplierMatched = false,
            RequiresSupplierReview = true,
            SupplierMatchedBy = "Name",
            InternalSupplierId = null,
            ExactSupplierId = null,
            SupplierMatchMessage = "Review required.",
            FileHash = "test-hash-123",
            CanCreateSupplier = true,
            HasNewBankDetails = true,
            MatchReasons = new() { "Reason1", "Reason2" }
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetStatus("review-comment-status-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceStatusResponse>(okResult.Value);

        Assert.NotNull(response.ReviewSummary);
        Assert.Equal("Looks good.", response.ReviewSummary.ReviewComment);
    }

    [Fact]
    public async Task GetStatus_ShouldReturnNotFound_WhenInvoiceDoesNotExist()
    {
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(), 
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetStatus("missing-id", CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task GetStatus_ShouldReturnParsedResponse_WithParsedInvoiceSummaryAndSupplierMatch()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "parsed-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.Parsed,
            Message = "Invoice parsed successfully.",
            CreatedAtUtc = DateTime.UtcNow,
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = "EUR",
            IsSupplierMatched = true,
            RequiresSupplierReview = false,
            SupplierMatchedBy = "BankAccount",
            InternalSupplierId = "internal-supplier-001",
            ExactSupplierId = "exact-supplier-001",
            SupplierMatchMessage = "Supplier matched successfully.",
            FileHash = "test-hash-123"
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetStatus("parsed-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceStatusResponse>(okResult.Value);

        Assert.Equal("parsed-123", response.InvoiceId);
        Assert.Equal(InvoiceStatuses.Parsed, response.Status);
        Assert.Equal("Invoice parsed successfully.", response.Message);
        Assert.Equal("Demo Supplier", response.SupplierName);
        Assert.Equal("INV-001", response.InvoiceNumber);
        Assert.Equal(new DateOnly(2026, 4, 1), response.InvoiceDate);
        Assert.Equal(123.45m, response.TotalAmount);
        Assert.Equal("EUR", response.Currency);
        Assert.True(response.IsSupplierMatched);
        Assert.False(response.RequiresSupplierReview);
        Assert.Equal("BankAccount", response.SupplierMatchedBy);
        Assert.Equal("internal-supplier-001", response.InternalSupplierId);
        Assert.Equal("exact-supplier-001", response.ExactSupplierId);
        Assert.Equal("Supplier matched successfully.", response.SupplierMatchMessage);
    }

    [Fact]
    public async Task GetStatus_ShouldReturnReviewFlags_WhenSupplierReviewIsRequired()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "review-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.Parsed,
            Message = "Invoice parsed successfully.",
            CreatedAtUtc = DateTime.UtcNow,
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = "EUR",
            IsSupplierMatched = false,
            RequiresSupplierReview = true,
            SupplierMatchedBy = "Name",
            InternalSupplierId = null,
            ExactSupplierId = null,
            SupplierMatchMessage = "Multiple supplier candidates found. Review required.",
            FileHash = "test-hash-123"
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetStatus("review-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceStatusResponse>(okResult.Value);

        Assert.Equal("review-123", response.InvoiceId);
        Assert.Equal(InvoiceStatuses.Parsed, response.Status);
        Assert.False(response.IsSupplierMatched);
        Assert.True(response.RequiresSupplierReview);
        Assert.Equal("Name", response.SupplierMatchedBy);
        Assert.Null(response.InternalSupplierId);
        Assert.Null(response.ExactSupplierId);
        Assert.Equal("Multiple supplier candidates found. Review required.", response.SupplierMatchMessage);
    }

    [Fact]
    public async Task GetById_ShouldReturnInvoiceDetails_WhenInvoiceExists()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "details-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.ReadyToPost,
            Message = InvoiceMessages.ReadyToPost,
            CreatedAtUtc = new DateTime(2026, 4, 8, 10, 30, 0, DateTimeKind.Utc),
            FileHash = "test-hash-details-123",
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = "EUR",
            IsSupplierMatched = true,
            RequiresSupplierReview = false,
            SupplierMatchedBy = SupplierMatchSources.BankAccount,
            InternalSupplierId = "internal-supplier-001",
            ExactSupplierId = "exact-supplier-001",
            SupplierMatchMessage = "Supplier matched successfully."
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore, 
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("details-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.Equal("details-123", response.InvoiceId);
        Assert.Equal("invoice.pdf", response.OriginalFileName);
        Assert.Equal(new DateTime(2026, 4, 8, 10, 30, 0, DateTimeKind.Utc), response.CreatedAtUtc);
        Assert.Equal(InvoiceStatuses.ReadyToPost, response.Status);
        Assert.Equal(InvoiceMessages.ReadyToPost, response.Message);
        Assert.Equal("Demo Supplier", response.SupplierName);
        Assert.Equal("INV-001", response.InvoiceNumber);
        Assert.Equal(new DateOnly(2026, 4, 1), response.InvoiceDate);
        Assert.Equal(123.45m, response.TotalAmount);
        Assert.Equal("EUR", response.Currency);
        Assert.True(response.IsSupplierMatched);
        Assert.False(response.RequiresSupplierReview);
        Assert.Equal("BankAccount", response.SupplierMatchedBy);
        Assert.Equal("internal-supplier-001", response.InternalSupplierId);
        Assert.Equal("exact-supplier-001", response.ExactSupplierId);
        Assert.Equal("Supplier matched successfully.", response.SupplierMatchMessage);
        Assert.NotNull(response.ReviewSummary);
        Assert.False(response.ReviewSummary.RequiresReview);
        Assert.False(response.ReviewSummary.CanCreateSupplier);
        Assert.False(response.ReviewSummary.HasNewBankDetails);
        Assert.Empty(response.ReviewSummary.Reasons);
        Assert.Equal(InvoiceMessages.ReadyToPost, response.ReviewSummary.CurrentDecisionMessage);
    }

    [Fact]
    public async Task GetById_ShouldReturnExtractionMetadata()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "extraction-details-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.Parsed,
            Message = "Invoice parsed successfully.",
            CreatedAtUtc = DateTime.UtcNow,
            FileHash = "test-hash-details-123",
            ExtractionModel = "FakeParser",
            ExtractionCompletedAtUtc = DateTime.UtcNow,
            RawExtractionJson = null,
            ExtractionWarnings = new() { "Field confidence low" },
            ExtractionError = null
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("extraction-details-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.Equal("FakeParser", response.ExtractionModel);
        Assert.NotNull(response.ExtractionCompletedAtUtc);
        Assert.Null(response.RawExtractionJson);
        Assert.Equal(new[] { "Field confidence low" }, response.ExtractionWarnings);
        Assert.Null(response.ExtractionError);
    }

    [Fact]
    public async Task GetById_ShouldIncludeReviewSummary_WhenInvoiceHasReviewData()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "review-details-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.Parsed,
            Message = "Invoice parsed successfully.",
            CreatedAtUtc = DateTime.UtcNow,
            ReviewedAtUtc = DateTime.UtcNow,
            ReviewDecision = ReviewDecisions.Approved,
            FileHash = "test-hash-details-123",
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = "EUR",
            IsSupplierMatched = false,
            RequiresSupplierReview = true,
            SupplierMatchedBy = "Name",
            InternalSupplierId = null,
            ExactSupplierId = null,
            SupplierMatchMessage = "Review required.",
            CanCreateSupplier = true,
            HasNewBankDetails = true,
            MatchReasons = new() { "Reason1", "Reason2" }
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("review-details-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.NotNull(response.ReviewSummary);
        Assert.True(response.ReviewSummary.RequiresReview);
        Assert.True(response.ReviewSummary.CanCreateSupplier);
        Assert.True(response.ReviewSummary.HasNewBankDetails);
        Assert.Equal(new[] { "Reason1", "Reason2" }, response.ReviewSummary.Reasons);
        Assert.Equal(ReviewDecisions.Approved, response.ReviewSummary.ReviewDecision);
        Assert.NotNull(response.ReviewSummary.ReviewedAtUtc);
        Assert.Equal("Invoice parsed successfully.", response.ReviewSummary.CurrentDecisionMessage);
    }

    [Fact]
    public async Task GetById_ShouldReturnReviewComment()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId = "review-comment-details-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = InvoiceStatuses.Parsed,
            Message = "Invoice parsed successfully.",
            CreatedAtUtc = DateTime.UtcNow,
            ReviewedAtUtc = DateTime.UtcNow,
            ReviewDecision = ReviewDecisions.Rejected,
            ReviewComment = "Customer requested more detail.",
            FileHash = "test-hash-details-123",
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = "EUR",
            IsSupplierMatched = false,
            RequiresSupplierReview = true,
            SupplierMatchedBy = "Name",
            InternalSupplierId = null,
            ExactSupplierId = null,
            SupplierMatchMessage = "Review required.",
            CanCreateSupplier = true,
            HasNewBankDetails = true,
            MatchReasons = new() { "Reason1", "Reason2" }
        });

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("review-comment-details-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.NotNull(response.ReviewSummary);
        Assert.Equal("Customer requested more detail.", response.ReviewSummary.ReviewComment);
    }

    [Fact]
    public async Task ListInvoices_ShouldReturnAllInvoices_WhenNoFiltersProvided()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-1", InvoiceStatuses.Parsed, ReviewDecisions.Approved, true), CancellationToken.None);
        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-2", InvoiceStatuses.NeedsReview, ReviewDecisions.Rejected, false), CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.List(null, null, null, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<List<InvoiceListItemResponse>>(okResult.Value);

        Assert.Equal(2, response.Count);
    }

    [Fact]
    public async Task ListInvoices_ShouldFilterByStatus()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-1", InvoiceStatuses.Parsed, ReviewDecisions.Approved, true), CancellationToken.None);
        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-2", InvoiceStatuses.NeedsReview, ReviewDecisions.Rejected, false), CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.List(InvoiceStatuses.Parsed, null, null, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<List<InvoiceListItemResponse>>(okResult.Value);

        Assert.Single(response);
        Assert.Equal("invoice-1", response[0].InvoiceId);
    }

    [Fact]
    public async Task ListInvoices_ShouldFilterByReviewDecision()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-1", InvoiceStatuses.Parsed, ReviewDecisions.Approved, true), CancellationToken.None);
        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-2", InvoiceStatuses.Parsed, ReviewDecisions.Rejected, false), CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.List(null, ReviewDecisions.Rejected, null, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<List<InvoiceListItemResponse>>(okResult.Value);

        Assert.Single(response);
        Assert.Equal("invoice-2", response[0].InvoiceId);
    }

    [Fact]
    public async Task ListInvoices_ShouldFilterByCanCreateSupplier()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-1", InvoiceStatuses.Parsed, ReviewDecisions.Approved, true), CancellationToken.None);
        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-2", InvoiceStatuses.Parsed, ReviewDecisions.Approved, false), CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.List(null, null, true, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<List<InvoiceListItemResponse>>(okResult.Value);

        Assert.Single(response);
        Assert.Equal("invoice-1", response[0].InvoiceId);
    }

    [Fact]
    public async Task ListInvoices_ShouldApplyCombinedFilters()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-1", InvoiceStatuses.Parsed, ReviewDecisions.Approved, true), CancellationToken.None);
        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-2", InvoiceStatuses.Parsed, ReviewDecisions.Rejected, true), CancellationToken.None);
        await uploadedInvoiceStore.SaveAsync(CreateInvoiceRecord("invoice-3", InvoiceStatuses.NeedsReview, ReviewDecisions.Rejected, true), CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.List(InvoiceStatuses.Parsed, ReviewDecisions.Rejected, true, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<List<InvoiceListItemResponse>>(okResult.Value);

        Assert.Single(response);
        Assert.Equal("invoice-2", response[0].InvoiceId);
    }

    private static UploadedInvoiceRecord CreateInvoiceRecord(
        string invoiceId,
        string status,
        string? reviewDecision,
        bool canCreateSupplier)
    {
        return new UploadedInvoiceRecord
        {
            InvoiceId = invoiceId,
            OriginalFileName = "invoice.pdf",
            StoredFilePath = Path.Combine("temp", "invoice.pdf"),
            Status = status,
            Message = "Message",
            CreatedAtUtc = DateTime.UtcNow,
            FileHash = Guid.NewGuid().ToString(),
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = "EUR",
            IsSupplierMatched = true,
            RequiresSupplierReview = false,
            SupplierMatchedBy = SupplierMatchSources.BankAccount,
            InternalSupplierId = "internal",
            ExactSupplierId = "exact",
            SupplierMatchMessage = "Match",
            ExactPostingStatus = null,
            ExactDocumentId = null,
            PostedToExactAtUtc = null,
            ExactPostingError = null,
            ReviewedAtUtc = null,
            ReviewDecision = reviewDecision,
            ReviewComment = null,
            CanCreateSupplier = canCreateSupplier,
            SupplierAddressLine = null,
            SupplierPostcode = null,
            SupplierCity = null,
            SupplierCountry = null,
            SupplierBankAccount = null,
            SupplierBicCode = null,
            HasNewBankDetails = false,
            MatchReasons = new List<string>()
        };
    }

    [Fact]
    public async Task GetById_ShouldReturnAcceptedInvoiceFields_WhenCorrectionsWereStored()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId             = "accepted-fields-123",
            OriginalFileName      = "invoice.pdf",
            StoredFilePath        = Path.Combine("temp", "invoice.pdf"),
            Status                = InvoiceStatuses.ReadyToPost,
            Message               = InvoiceMessages.ReadyToPost,
            CreatedAtUtc          = DateTime.UtcNow,
            FileHash              = "hash-accepted-123",
            SupplierName          = "Corrected BV",
            InvoiceNumber         = "INV-CORRECTED",
            InvoiceDate           = new DateOnly(2026, 3, 1),
            TotalAmount           = 999.99m,
            Currency              = "GBP",
            AcceptedSupplierName  = "Corrected BV",
            AcceptedInvoiceNumber = "INV-CORRECTED",
            AcceptedInvoiceDate   = new DateOnly(2026, 3, 1),
            AcceptedTotalAmount   = 999.99m,
            AcceptedCurrency      = "GBP"
        }, CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("accepted-fields-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.NotNull(response.AcceptedFields);
        Assert.Equal("Corrected BV",            response.AcceptedFields.SupplierName);
        Assert.Equal("INV-CORRECTED",           response.AcceptedFields.InvoiceNumber);
        Assert.Equal(new DateOnly(2026, 3, 1),  response.AcceptedFields.InvoiceDate);
        Assert.Equal(999.99m,                   response.AcceptedFields.TotalAmount);
        Assert.Equal("GBP",                     response.AcceptedFields.Currency);
    }

    [Fact]
    public async Task GetById_ShouldReturnNullAcceptedFields_WhenNoCorrectionsWereStored()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId        = "no-corrections-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath   = Path.Combine("temp", "invoice.pdf"),
            Status           = InvoiceStatuses.ReadyToPost,
            Message          = InvoiceMessages.ReadyToPost,
            CreatedAtUtc     = DateTime.UtcNow,
            FileHash         = "hash-no-corrections-123",
            SupplierName     = "Original Supplier",
            InvoiceNumber    = "INV-001",
            TotalAmount      = 100.00m,
            Currency         = "EUR"
        }, CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("no-corrections-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.Null(response.AcceptedFields);
    }

    [Fact]
    public async Task GetById_ShouldReturnNotFound_WhenInvoiceDoesNotExist()
    {
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("missing-details-id", CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task GetById_ShouldReturnExtractedFields_WhenRawExtractionJsonIsPresent()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        var rawJson = """
            {
                "supplier_name": "Acme BV",
                "invoice_number": "INV-9999",
                "invoice_date": "2026-03-15",
                "total_amount": 250.00,
                "currency": "EUR"
            }
            """;

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId        = "extracted-fields-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath   = Path.Combine("temp", "invoice.pdf"),
            Status           = InvoiceStatuses.ReadyToPost,
            Message          = InvoiceMessages.ReadyToPost,
            CreatedAtUtc     = DateTime.UtcNow,
            FileHash         = "hash-extracted-123",
            RawExtractionJson = rawJson
        }, CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("extracted-fields-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.NotNull(response.ExtractedFields);
        Assert.Equal("Acme BV",              response.ExtractedFields.SupplierName);
        Assert.Equal("INV-9999",             response.ExtractedFields.InvoiceNumber);
        Assert.Equal(new DateOnly(2026, 3, 15), response.ExtractedFields.InvoiceDate);
        Assert.Equal(250.00m,                response.ExtractedFields.TotalAmount);
        Assert.Equal("EUR",                  response.ExtractedFields.Currency);
    }

    [Fact]
    public async Task GetById_ShouldReturnNullExtractedFields_WhenRawExtractionJsonIsNull()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId         = "no-raw-json-123",
            OriginalFileName  = "invoice.pdf",
            StoredFilePath    = Path.Combine("temp", "invoice.pdf"),
            Status            = InvoiceStatuses.Parsed,
            Message           = "Invoice parsed successfully.",
            CreatedAtUtc      = DateTime.UtcNow,
            FileHash          = "hash-no-raw-123",
            RawExtractionJson = null
        }, CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("no-raw-json-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.Null(response.ExtractedFields);
    }

    [Fact]
    public async Task GetById_ShouldReturnNullExtractedFields_WhenRawExtractionJsonIsMalformed()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId         = "malformed-json-123",
            OriginalFileName  = "invoice.pdf",
            StoredFilePath    = Path.Combine("temp", "invoice.pdf"),
            Status            = InvoiceStatuses.ExtractionFailed,
            Message           = "Extraction failed.",
            CreatedAtUtc      = DateTime.UtcNow,
            FileHash          = "hash-malformed-123",
            RawExtractionJson = "this is not valid json {"
        }, CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("malformed-json-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.Null(response.ExtractedFields);
    }

    [Fact]
    public async Task GetById_ShouldShowExtractedAndAcceptedAsDiff_WhenCorrectionsMadeAfterExtraction()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        var rawJson = """
            {
                "supplier_name": "Original BV",
                "invoice_number": "INV-ORIG",
                "invoice_date": "2026-01-01",
                "total_amount": 100.00,
                "currency": "EUR"
            }
            """;

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId             = "diff-fields-123",
            OriginalFileName      = "invoice.pdf",
            StoredFilePath        = Path.Combine("temp", "invoice.pdf"),
            Status                = InvoiceStatuses.ReadyToPost,
            Message               = InvoiceMessages.ReadyToPost,
            CreatedAtUtc          = DateTime.UtcNow,
            FileHash              = "hash-diff-123",
            RawExtractionJson     = rawJson,
            SupplierName          = "Corrected BV",
            InvoiceNumber         = "INV-CORRECTED",
            TotalAmount           = 500.00m,
            Currency              = "GBP",
            AcceptedSupplierName  = "Corrected BV",
            AcceptedInvoiceNumber = "INV-CORRECTED",
            AcceptedTotalAmount   = 500.00m,
            AcceptedCurrency      = "GBP",
            ExactSupplierId       = "exact-1"
        }, CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("diff-fields-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.NotNull(response.ExtractedFields);
        Assert.Equal("Original BV",  response.ExtractedFields.SupplierName);
        Assert.Equal("INV-ORIG",     response.ExtractedFields.InvoiceNumber);
        Assert.Equal(100.00m,        response.ExtractedFields.TotalAmount);
        Assert.Equal("EUR",          response.ExtractedFields.Currency);

        Assert.NotNull(response.AcceptedFields);
        Assert.Equal("Corrected BV",   response.AcceptedFields.SupplierName);
        Assert.Equal("INV-CORRECTED",  response.AcceptedFields.InvoiceNumber);
        Assert.Equal(500.00m,          response.AcceptedFields.TotalAmount);
        Assert.Equal("GBP",            response.AcceptedFields.Currency);
    }

    [Fact]
    public async Task ApproveReview_ShouldPassCommentToService()
    {
        var fakeReviewService = new FakeInvoiceReviewService();
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            fakeReviewService,
            new FakeInvoiceRetryService());

        var request = new ApproveReviewRequest
        {
            Comment = "Approving with no issues."
        };

        var result = await controller.ApproveReview("approve-id", request, CancellationToken.None);

        Assert.IsType<OkResult>(result);
        Assert.Equal("Approving with no issues.", fakeReviewService.LastApprovedReviewComment);
    }

    [Fact]
    public async Task RejectReview_ShouldPassCommentToService()
    {
        var fakeReviewService = new FakeInvoiceReviewService();
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            fakeReviewService,
            new FakeInvoiceRetryService());

        var request = new ReviewDecisionRequest
        {
            Comment = "Rejected due to missing supplier details."
        };

        var result = await controller.RejectReview("reject-id", request, CancellationToken.None);

        Assert.IsType<OkResult>(result);
        Assert.Equal("Rejected due to missing supplier details.", fakeReviewService.LastRejectedReviewComment);
    }

    [Fact]
    public async Task ImportFromFolder_ShouldReturnInvalid_WhenParsedInvoiceIsMissingRequiredFields()
    {
        var folderPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        Directory.CreateDirectory(folderPath);
        var filePath = Path.Combine(folderPath, "invoice.pdf");
        await File.WriteAllBytesAsync(filePath, new byte[] { 1, 2, 3 });

        try
        {
            var controller = new InvoicesController(
                new LocalInvoiceFolderReader(),
                new InvalidInvoiceParser(),
                new FakeSupplierMatcher(),
                new FakeInvoiceUploadService(),
                new FakeUploadedInvoiceStore(),
                new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

            var request = new ImportInvoicesFromFolderRequest
            {
                FolderPath = folderPath
            };

            var result = await controller.ImportFromFolder(request, CancellationToken.None);

            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var response = Assert.IsType<ImportInvoicesFromFolderResponse>(okResult.Value);

            Assert.Equal(InvoiceStatuses.Invalid, response.Status);
            Assert.False(response.IsSupplierMatched);
            Assert.False(response.RequiresSupplierReview);
            Assert.Contains("Missing required fields:", response.SupplierMatchMessage);
        }
        finally
        {
            Directory.Delete(folderPath, true);
        }
    }


    [Fact]
    public async Task ImportFromFolder_ShouldReturnInvalid_WhenCurrencyIsNotValid()
    {
        var folderPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        Directory.CreateDirectory(folderPath);
        var filePath = Path.Combine(folderPath, "invoice.pdf");
        await File.WriteAllBytesAsync(filePath, new byte[] { 1, 2, 3 });

        try
        {
            var matcher = new CountingSupplierMatcher();
            var controller = new InvoicesController(
                new LocalInvoiceFolderReader(),
                new InvalidCurrencyParser(),
                matcher,
                new FakeInvoiceUploadService(),
                new FakeUploadedInvoiceStore(),
                new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

            var request = new ImportInvoicesFromFolderRequest
            {
                FolderPath = folderPath
            };

            var result = await controller.ImportFromFolder(request, CancellationToken.None);

            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var response = Assert.IsType<ImportInvoicesFromFolderResponse>(okResult.Value);

            Assert.Equal(InvoiceStatuses.Invalid, response.Status);
            Assert.Equal(InvoiceMessages.MissingRequiredFields(["Currency"]), response.SupplierMatchMessage);
            Assert.Equal("Euro", response.Currency);
            Assert.Equal(0, matcher.CallCount);
        }
        finally
        {
            Directory.Delete(folderPath, true);
        }
    }

    [Fact]
    public async Task ImportFromFolder_ShouldReturnReadyToPost_WhenInvoiceIsValidAndSupplierIsMatchedWithoutReview()
    {
        var folderPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        Directory.CreateDirectory(folderPath);
        var filePath = Path.Combine(folderPath, "invoice.pdf");
        await File.WriteAllBytesAsync(filePath, new byte[] { 1, 2, 3 });

        try
        {
            var controller = new InvoicesController(
                new LocalInvoiceFolderReader(),
                new FakeInvoiceParser(),
                new FakeSupplierMatcher(),
                new FakeInvoiceUploadService(),
                new FakeUploadedInvoiceStore(),
                new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

            var request = new ImportInvoicesFromFolderRequest
            {
                FolderPath = folderPath
            };

            var result = await controller.ImportFromFolder(request, CancellationToken.None);

            var okResult = Assert.IsType<OkObjectResult>(result.Result);
            var response = Assert.IsType<ImportInvoicesFromFolderResponse>(okResult.Value);

            Assert.Equal(InvoiceStatuses.ReadyToPost, response.Status);
            Assert.True(response.IsSupplierMatched);
            Assert.False(response.RequiresSupplierReview);
            Assert.Equal("exact-supplier-001", response.ExactSupplierId);
        }
        finally
        {
            Directory.Delete(folderPath, true);
        }
    }


    [Fact]
    public async Task Upload_ShouldReturnInvalidResponse_WithMissingFields_WhenUploadServiceReturnsInvalid()
    {
        var uploadService = new FakeInvoiceUploadService
        {
            Response = new UploadInvoiceAcceptedResponse
            {
                InvoiceId = "invalid-123",
                Status = InvoiceStatuses.Invalid,
                Message = "Missing required fields: SupplierName, InvoiceNumber",
                MissingFields = new List<string>
            {
                "SupplierName",
                "InvoiceNumber"
            }
            }
        };

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            uploadService,
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        await using var stream = new MemoryStream(new byte[] { 1, 2, 3, 4 });
        var formFile = new FormFile(stream, 0, stream.Length, "file", "invoice.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf"
        };

        var request = new UploadInvoiceRequest
        {
            File = formFile
        };

        var result = await controller.Upload(request, CancellationToken.None);

        var acceptedResult = Assert.IsType<AcceptedResult>(result.Result);
        var response = Assert.IsType<UploadInvoiceAcceptedResponse>(acceptedResult.Value);

        Assert.Equal("invalid-123", response.InvoiceId);
        Assert.Equal(InvoiceStatuses.Invalid, response.Status);
        Assert.Equal("Missing required fields: SupplierName, InvoiceNumber", response.Message);
        Assert.Equal(2, response.MissingFields.Count);
        Assert.Contains("SupplierName", response.MissingFields);
        Assert.Contains("InvoiceNumber", response.MissingFields);
    }

    [Fact]
    public async Task ApproveReview_ShouldReturnOk_WhenApprovalSucceeds()
    {
        var reviewService = new FakeInvoiceReviewService();

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            reviewService,
            new FakeInvoiceRetryService());

        var result = await controller.ApproveReview("invoice-123", null, CancellationToken.None);

        Assert.IsType<OkResult>(result);
        Assert.Equal(1, reviewService.ApproveCallsCount);
        Assert.Equal("invoice-123", reviewService.LastApprovedInvoiceId);
    }

    [Fact]
    public async Task ApproveReview_ShouldReturnNotFound_WhenInvoiceDoesNotExist()
    {
        var reviewService = new FakeInvoiceReviewService
        {
            ApproveException = new KeyNotFoundException("Not found")
        };

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            reviewService,
            new FakeInvoiceRetryService());

        var result = await controller.ApproveReview("missing-invoice", null, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ApproveReview_ShouldReturnBadRequest_WhenInvoiceIsNotInNeedsReviewOrHasNoSafeNextStep()
    {
        var reviewService = new FakeInvoiceReviewService
        {
            ApproveException = new InvalidOperationException("Invalid state")
        };

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            reviewService,
            new FakeInvoiceRetryService());

        var result = await controller.ApproveReview("invalid-invoice", null, CancellationToken.None);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);

        Assert.Equal("The invoice review action could not be completed.", badRequestResult.Value);
    }

    [Fact]
    public async Task RejectReview_ShouldReturnOk_WhenRejectionSucceeds()
    {
        var reviewService = new FakeInvoiceReviewService();

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            reviewService,
            new FakeInvoiceRetryService());

        var result = await controller.RejectReview("invoice-123", null, CancellationToken.None);

        Assert.IsType<OkResult>(result);
        Assert.Equal(1, reviewService.RejectCallsCount);
        Assert.Equal("invoice-123", reviewService.LastRejectedInvoiceId);
    }

    [Fact]
    public async Task RejectReview_ShouldReturnNotFound_WhenInvoiceDoesNotExist()
    {
        var reviewService = new FakeInvoiceReviewService
        {
            RejectException = new KeyNotFoundException("Not found")
        };

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            reviewService,
            new FakeInvoiceRetryService());

        var result = await controller.RejectReview("missing-invoice", null, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task RejectReview_ShouldReturnBadRequest_WhenInvoiceIsNotInNeedsReview()
    {
        var reviewService = new FakeInvoiceReviewService
        {
            RejectException = new InvalidOperationException("Invalid state")
        };

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            reviewService,
            new FakeInvoiceRetryService());

        var result = await controller.RejectReview("invalid-invoice", null, CancellationToken.None);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);

        Assert.Equal("The invoice review action could not be completed.", badRequestResult.Value);
    }

    [Fact]
    public async Task ApproveReview_ShouldPassReviewedByFromSubClaimToService()
    {
        var reviewService = new FakeInvoiceReviewService();
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            reviewService,
            new FakeInvoiceRetryService());

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("sub", "reviewer-sub-123") }, "test"))
            }
        };

        await controller.ApproveReview("invoice-123", null, CancellationToken.None);

        Assert.Equal("reviewer-sub-123", reviewService.LastReviewedBy);
    }

    [Fact]
    public async Task RejectReview_ShouldPassReviewedByFromSubClaimToService()
    {
        var reviewService = new FakeInvoiceReviewService();
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            reviewService,
            new FakeInvoiceRetryService());

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("sub", "reviewer-sub-456") }, "test"))
            }
        };

        await controller.RejectReview("invoice-456", null, CancellationToken.None);

        Assert.Equal("reviewer-sub-456", reviewService.LastReviewedBy);
    }

    [Fact]
    public async Task Upload_ShouldPassUploadedByFromSubClaimToService()
    {
        var uploadService = new FakeInvoiceUploadService();
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            uploadService,
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("sub", "uploader-sub-789") }, "test"))
            }
        };

        await using var stream = new MemoryStream(new byte[] { 1, 2, 3, 4 });
        var formFile = new FormFile(stream, 0, stream.Length, "file", "invoice.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf"
        };
        await controller.Upload(new UploadInvoiceRequest { File = formFile }, CancellationToken.None);

        Assert.Equal("uploader-sub-789", uploadService.LastUploadedBy);
    }

    [Fact]
    public async Task RetryExtraction_ShouldReturnOk_WithResponse_WhenRetrySucceeds()
    {
        var retryService = new FakeInvoiceRetryService
        {
            Response = new RetryExtractionResponse
            {
                InvoiceId = "retry-invoice-123",
                Status    = "ReadyToPost",
                Message   = "Retry succeeded."
            }
        };

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            retryService);

        var result = await controller.RetryExtraction("retry-invoice-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<RetryExtractionResponse>(okResult.Value);
        Assert.Equal("retry-invoice-123", response.InvoiceId);
        Assert.Equal("ReadyToPost", response.Status);
    }

    [Fact]
    public async Task RetryExtraction_ShouldPassInvoiceIdToService()
    {
        var retryService = new FakeInvoiceRetryService();
        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            retryService);

        await controller.RetryExtraction("target-id", CancellationToken.None);

        Assert.Equal("target-id", retryService.LastRetryInvoiceId);
    }

    [Fact]
    public async Task RetryExtraction_ShouldReturnNotFound_WhenInvoiceDoesNotExist()
    {
        var retryService = new FakeInvoiceRetryService
        {
            RetryException = new KeyNotFoundException("Invoice not found.")
        };

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            retryService);

        var result = await controller.RetryExtraction("missing-id", CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task RetryExtraction_ShouldReturnBadRequest_WhenInvoiceIsNotInExtractionFailedStatus()
    {
        var retryService = new FakeInvoiceRetryService
        {
            RetryException = new InvalidOperationException("Invoice is not in ExtractionFailed status.")
        };

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            new FakeUploadedInvoiceStore(),
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            retryService);

        var result = await controller.RetryExtraction("wrong-status-id", CancellationToken.None);

        var badRequestResult = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Invoice is not in ExtractionFailed status.", badRequestResult.Value);
    }

    [Fact]
    public async Task GetById_ShouldReturnUploadedByAndReviewedBy_WhenBothAreStored()
    {
        var uploadedInvoiceStore = new FakeUploadedInvoiceStore();

        await uploadedInvoiceStore.SaveAsync(new UploadedInvoiceRecord
        {
            InvoiceId        = "audit-fields-123",
            OriginalFileName = "invoice.pdf",
            StoredFilePath   = Path.Combine("temp", "invoice.pdf"),
            Status           = InvoiceStatuses.ReadyToPost,
            Message          = InvoiceMessages.ReadyToPost,
            CreatedAtUtc     = DateTime.UtcNow,
            FileHash         = "hash-audit-123",
            UploadedBy       = "uploader@example.com",
            ReviewedBy       = "reviewer@example.com"
        }, CancellationToken.None);

        var controller = new InvoicesController(
            new LocalInvoiceFolderReader(),
            new FakeInvoiceParser(),
            new FakeSupplierMatcher(),
            new FakeInvoiceUploadService(),
            uploadedInvoiceStore,
            new InvoiceParseResultValidator(),
            new FakeInvoiceReviewService(),
            new FakeInvoiceRetryService());

        var result = await controller.GetById("audit-fields-123", CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<GetInvoiceDetailsResponse>(okResult.Value);

        Assert.Equal("uploader@example.com", response.UploadedBy);
        Assert.Equal("reviewer@example.com", response.ReviewedBy);
    }
}

file sealed class InvalidCurrencyParser : IInvoiceParser
{
    public Task<InvoiceParseResult> ParseAsync(FolderInvoiceFile file, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new InvoiceParseResult
        {
            SupplierName = "Demo Supplier",
            InvoiceNumber = "INV-001",
            InvoiceDate = new DateOnly(2026, 4, 1),
            TotalAmount = 123.45m,
            Currency = "Euro"
        });
    }
}

file sealed class CountingSupplierMatcher : ISupplierMatcher
{
    public int CallCount { get; private set; }

    public Task<SupplierMatchResult> MatchAsync(InvoiceParseResult parseResult, CancellationToken cancellationToken = default)
    {
        CallCount++;

        return Task.FromResult(new SupplierMatchResult
        {
            IsMatched = true,
            ExactSupplierId = "exact-supplier-001"
        });
    }
}

file sealed class InvalidInvoiceParser : IInvoiceParser
{
    public Task<InvoiceParseResult> ParseAsync(FolderInvoiceFile file, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new InvoiceParseResult
        {
            SupplierName = string.Empty,
            InvoiceNumber = string.Empty,
            InvoiceDate = null,
            TotalAmount = null,
            Currency = string.Empty
        });
    }
}
