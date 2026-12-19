using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Models;

public partial class db24804Context
{
    public virtual DbSet<Material> Materials { get; set; }
    public virtual DbSet<MaterialWarehouse> MaterialWarehouses { get; set; }
    public virtual DbSet<MaterialStockLevel> MaterialStockLevels { get; set; }
    public virtual DbSet<MaterialStockMovement> MaterialStockMovements { get; set; }
    public virtual DbSet<MaterialPurchaseInvoice> MaterialPurchaseInvoices { get; set; }
    public virtual DbSet<MaterialPurchaseInvoiceLine> MaterialPurchaseInvoiceLines { get; set; }
    public virtual DbSet<MaterialPurchaseInvoiceAttachment> MaterialPurchaseInvoiceAttachments { get; set; }
    public virtual DbSet<MaterialIssueRequest> MaterialIssueRequests { get; set; }
    public virtual DbSet<MaterialIssueReturn> MaterialIssueReturns { get; set; }
    public virtual DbSet<MaterialPurchaseRequest> MaterialPurchaseRequests { get; set; }
    public virtual DbSet<MaterialPurchaseRequestLine> MaterialPurchaseRequestLines { get; set; }
    public virtual DbSet<MaterialPurchaseRequestAllocation> MaterialPurchaseRequestAllocations { get; set; }
}
