namespace Fulfillment.Application.Services.Inventory;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fulfillment.Application.Common.Results;
using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Interfaces.AI;
using Fulfillment.Application.Interfaces.Excel;
using Microsoft.EntityFrameworkCore;

public sealed class InventoryImportService : IInventoryImportService
{
    private readonly IFulfillmentDbContext _dbContext;
    private readonly IAiSchemaInferenceService? _aiSchemaInferenceService;
    private readonly IInventoryExcelParser? _excelParser;

    public InventoryImportService(
        IFulfillmentDbContext dbContext,
        IAiSchemaInferenceService? aiSchemaInferenceService = null,
        IInventoryExcelParser? excelParser = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _aiSchemaInferenceService = aiSchemaInferenceService;
        _excelParser = excelParser;
    }

    public async Task<Result<InventoryImportPreviewResponse>> PreviewImportAsync(
        Stream fileStream,
        string fileName,
        Guid? warehouseId,
        Guid currentUserId,
        bool isAdmin = false,
        CancellationToken cancellationToken = default)
    {
        if (_excelParser == null)
        {
            return Error.Unavailable("EXCEL_PARSER_NOT_CONFIGURED", "Excel parser service is not configured.");
        }

        var warehouseResult = await InventoryHelpers.ResolveEffectiveWarehouseIdAsync(_dbContext, warehouseId, currentUserId, isAdmin, cancellationToken);
        if (warehouseResult.IsFailure)
            return warehouseResult.Error;

        var effectiveWarehouseId = warehouseResult.Value;

        if (fileStream.CanSeek)
        {
            fileStream.Position = 0;
        }

        var sampleRows = await _excelParser.ExtractSampleRowsAsync(fileStream, fileName, maxRows: 10, cancellationToken);

        var schema = _aiSchemaInferenceService != null
            ? await _aiSchemaInferenceService.InferSchemaAsync(sampleRows, cancellationToken)
            : new TableSchemaInferenceResult(
                HeaderRowIndex: 0,
                SkuColIndex: 0,
                QuantityColIndex: 1,
                OperationColIndex: -1,
                NoteColIndex: -1,
                Mode: "SINGLE_QTY_COL",
                IntakeKeywords: new List<string> { "nhập", "+" },
                AdjustKeywords: new List<string> { "xuất", "-" });

        if (fileStream.CanSeek)
        {
            fileStream.Position = 0;
        }

        var parsedRows = await _excelParser.ParseAllRowsAsync(fileStream, fileName, schema, cancellationToken);

        var existingItems = await _dbContext.InventoryItems
            .AsNoTracking()
            .Where(i => i.WarehouseId == effectiveWarehouseId)
            .ToListAsync(cancellationToken);

        var existingSkuMap = existingItems.ToDictionary(i => i.SkuId, i => i);

        var readyItems = new List<InventoryImportPreviewItem>();
        var unmatchedItems = new List<InventoryImportUnmatchedItem>();

        foreach (var row in parsedRows)
        {
            if (string.IsNullOrWhiteSpace(row.RawSkuCode))
            {
                continue;
            }

            if (Guid.TryParse(row.RawSkuCode, out var skuGuid))
            {
                if (existingSkuMap.TryGetValue(skuGuid, out var existingItem))
                {
                    var newTotal = existingItem.TotalQuantity + row.Quantity;
                    readyItems.Add(new InventoryImportPreviewItem(
                        RowNumber: row.RowNumber,
                        SkuId: skuGuid,
                        SkuCode: row.RawSkuCode,
                        Quantity: row.Quantity,
                        Note: row.Note,
                        IsValid: newTotal >= 0,
                        ErrorMessage: newTotal < 0 ? $"Resulting stock ({newTotal}) cannot be negative." : null));
                }
                else if (row.Quantity < 0)
                {
                    unmatchedItems.Add(new InventoryImportUnmatchedItem(
                        RowNumber: row.RowNumber,
                        RawSkuCode: row.RawSkuCode,
                        Quantity: row.Quantity,
                        Note: row.Note,
                        Reason: "CANNOT_DEDUCT_UNINITIALIZED_SKU"));
                }
                else
                {
                    readyItems.Add(new InventoryImportPreviewItem(
                        RowNumber: row.RowNumber,
                        SkuId: skuGuid,
                        SkuCode: row.RawSkuCode,
                        Quantity: row.Quantity,
                        Note: row.Note,
                        IsValid: true,
                        ErrorMessage: null));
                }
            }
            else
            {
                unmatchedItems.Add(new InventoryImportUnmatchedItem(
                    RowNumber: row.RowNumber,
                    RawSkuCode: row.RawSkuCode,
                    Quantity: row.Quantity,
                    Note: row.Note,
                    Reason: "SKU_NOT_FOUND"));
            }
        }

        return new InventoryImportPreviewResponse(
            WarehouseId: effectiveWarehouseId,
            TotalRowsRead: parsedRows.Count,
            ReadyToImportItems: readyItems,
            UnmatchedNewItems: unmatchedItems);
    }
}
