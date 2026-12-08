using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

public interface IMaterialService
{
    // الكتالوج
    Task<List<MaterialDto>> GetMaterialsAsync(string? search = null);
    Task<List<MaterialDto>> GetActiveMaterialsAsync();
    Task<(bool Success, string Message, int? MaterialId)> SaveMaterialAsync(MaterialDto dto, string currentUserName);

    // تعيين مخازن الخامات
    Task<List<MaterialWarehouseDto>> GetFactoryWarehousesAsync();
    Task<List<MaterialWarehouseDto>> GetDesignatedWarehousesAsync();
    Task<(bool Success, string Message)> DesignateWarehouseAsync(int warehouseId, string currentUserName);
    Task<(bool Success, string Message)> UndesignateWarehouseAsync(int warehouseId, string currentUserName);

    // الأرصدة والحركات
    Task<List<MaterialStockLevelDto>> GetStockLevelsAsync(int warehouseId);
    Task<List<MaterialStockMovementDto>> GetStockMovementsAsync(int warehouseId);

    // قيمة المخزون الإجمالية بآخر سعر شراء — للأدمن ومدير الحسابات والمحاسب فقط، ولغيرهم null
    Task<decimal?> GetTotalStockValueAsync();
}
