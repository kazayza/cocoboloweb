using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Models;

/// <summary>
/// كيانات «ما الجديد والمناسبات» — partial للـ DbContext، والتكوين
/// بسمات النموذج نفسه فلا حاجة لتعديل OnModelCreating الرئيسي.
/// </summary>
public partial class db24804Context
{
    public virtual DbSet<Announcement> Announcements { get; set; }

    public virtual DbSet<AnnouncementView> AnnouncementViews { get; set; }
}
