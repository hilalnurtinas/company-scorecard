using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Application.Features.Customers;
using CompanyScorecard.Application.Features.Customers.Commands.CreateCustomers;
using CompanyScorecard.Application.Features.Customers.Rules;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Imports.Customers;

/// <summary>Önizleme satırı (Req 8): kart kurallarıyla normalleşmiş alanlar.</summary>
public sealed record CustomerImportSampleRow(
    string Title,
    string? ContactName,
    string? Email,
    string? Phone,
    IReadOnlyList<string> Tags
);

public sealed record CustomerImportPreviewResponse(
    bool Valid,
    int CustomerCount,
    IReadOnlyList<string> IgnoredColumns,
    IReadOnlyList<CustomerImportSampleRow> Sample,
    IReadOnlyList<CellError> Errors,
    int MoreErrorCount
);

public sealed record CustomerImportResultResponse(
    bool Imported,
    int ImportedCount,
    IReadOnlyList<CellError> Errors,
    int MoreErrorCount
);

/// <summary>Aktarım uçlarının ortak rol listesi (Req 1): Sahip ve Satış.</summary>
internal static class CustomerImporters
{
    public static readonly string[] Roles = [UserRoleNames.Owner, UserRoleNames.Sales];
    public const int SampleSize = 10;
}

/// <summary>Önizleme (Req 8): dosyayı okur ve doğrular, <b>hiçbir şey yazmaz</b>.</summary>
public sealed record PreviewCustomerImportCommand(ImportUploadReader Upload)
    : IRequest<CustomerImportPreviewResponse>,
        ISecuredRequest
{
    public string[] Roles => CustomerImporters.Roles;
}

public sealed class PreviewCustomerImportCommandHandler(
    CustomerBusinessRules rules,
    CustomerImportValidation validation
) : IRequestHandler<PreviewCustomerImportCommand, CustomerImportPreviewResponse>
{
    public async Task<CustomerImportPreviewResponse> Handle(
        PreviewCustomerImportCommand request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var upload = await request.Upload(cancellationToken);
        CustomerImportCheck check;
        await using (upload.File)
        {
            check = await validation.CheckAsync(upload.File, upload.Length, cancellationToken);
        }

        return new CustomerImportPreviewResponse(
            check.IsValid,
            check.IsValid ? check.Rows.Count : 0,
            check.IgnoredColumns,
            check.IsValid ? [.. check.Rows.Take(CustomerImporters.SampleSize).Select(Sample)] : [],
            check.Errors,
            check.MoreErrorCount
        );
    }

    private static CustomerImportSampleRow Sample(CustomerImportRow row) =>
        new(
            CustomerText.Normalize(row.Title),
            CustomerText.NormalizeOptional(row.ContactName),
            CustomerText.NormalizeOptional(row.Email),
            CustomerText.NormalizeOptional(row.Phone),
            CustomerText.NormalizeTags(row.Tags)
        );
}

/// <summary>
/// Aktarım (Req 9–10): dosyayı yeniden doğrular; geçerliyse müşterileri Customers modülünün komutuyla ve aktarım
/// olayını tek transaction'da yazar (hep-ya-hiç). Unvan arada alınmışsa hiçbir şey yazılmaz; dosya mevcut kartlara
/// karşı yeniden doğrulanır ve çakışan satırlar döner.
/// </summary>
public sealed record ImportCustomersCommand(ImportUploadReader Upload)
    : IRequest<CustomerImportResultResponse>,
        ISecuredRequest
{
    public string[] Roles => CustomerImporters.Roles;
}

public sealed class ImportCustomersCommandHandler(
    CustomerBusinessRules rules,
    ITenantContext tenantContext,
    CustomerImportValidation validation,
    ICustomerRepository customers,
    IChainTransaction chain,
    IEventLog eventLog,
    ISender sender,
    TimeProvider timeProvider
) : IRequestHandler<ImportCustomersCommand, CustomerImportResultResponse>
{
    public async Task<CustomerImportResultResponse> Handle(
        ImportCustomersCommand request,
        CancellationToken cancellationToken
    )
    {
        var organizationId = rules.EnsureSession();
        var userId = tenantContext.UserId!.Value;
        var upload = await request.Upload(cancellationToken);
        CustomerImportCheck check;
        await using (upload.File)
        {
            check = await validation.CheckAsync(upload.File, upload.Length, cancellationToken);
        }

        if (!check.IsValid)
        {
            return new CustomerImportResultResponse(false, 0, check.Errors, check.MoreErrorCount);
        }

        try
        {
            var count = await chain.ExecuteAsync(
                async ct =>
                {
                    eventLog.Append(
                        EventLogEntry.CustomersImported(
                            organizationId,
                            Guid.CreateVersion7(timeProvider.GetUtcNow()),
                            check.Rows.Count,
                            userId,
                            timeProvider.GetUtcNow()
                        )
                    );
                    return await sender.Send(
                        new CreateCustomersCommand([.. check.Rows.Cast<ICustomerFields>()]),
                        ct
                    );
                },
                cancellationToken
            );
            return new CustomerImportResultResponse(true, count, [], 0);
        }
        catch (CustomerTitleTakenException)
        {
            // Önizlemeden ya da doğrulamadan sonra başka biri aynı unvanı açtı: satırları güncel kartlara karşı bildir.
            var existing = await customers.ListTitleKeysAsync(cancellationToken);
            var recheck = CustomerImportValidation.Validate(
                new CustomerImportSheetResult(check.Rows, check.IgnoredColumns, []),
                existing
            );
            if (recheck.IsValid)
            {
                throw;
            }

            return new CustomerImportResultResponse(
                false,
                0,
                recheck.Errors,
                recheck.MoreErrorCount
            );
        }
    }
}

/// <summary>Şablon (Req 2): tek sayfa "Müşteriler", beş başlık.</summary>
public sealed record GetCustomerImportTemplateQuery : IRequest<byte[]>, ISecuredRequest
{
    public string[] Roles => CustomerImporters.Roles;
}

public sealed class GetCustomerImportTemplateQueryHandler(
    CustomerBusinessRules rules,
    ISpreadsheetWriter writer
) : IRequestHandler<GetCustomerImportTemplateQuery, byte[]>
{
    public Task<byte[]> Handle(
        GetCustomerImportTemplateQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        return Task.FromResult(writer.Template("Müşteriler", CustomerImportSheet.Headers));
    }
}
