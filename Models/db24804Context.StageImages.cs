using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Models;

public partial class db24804Context
{
    public virtual DbSet<ProductionStageImage> ProductionStageImages { get; set; }
    public virtual DbSet<ProductionStageImageNotice> ProductionStageImageNotices { get; set; }
}
