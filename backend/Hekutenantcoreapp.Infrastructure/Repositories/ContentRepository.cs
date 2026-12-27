using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Domain.Entities;
using Hekutenantcoreapp.Domain.Enums;
using Hekutenantcoreapp.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Hekutenantcoreapp.Infrastructure.Repositories;

// Ported verbatim from hekucoreapp 2026-09-11 (namespace only) — every query here is
// automatically tenant-filtered by the DbContext's ITenantScoped query filter (ContentItem/
// StoredFile both implement it), and TenantId is auto-stamped on insert. No tenant-aware code
// needed in this class at all.
public class ContentRepository : IContentRepository
{
    private readonly HekutenantcoreappDbContext _context;

    public ContentRepository(HekutenantcoreappDbContext context)
    {
        _context = context;
    }

    public async Task<ContentItem?> GetByIdAsync(int id) =>
        await _context.ContentItems.Include(c => c.StoredFile).FirstOrDefaultAsync(c => c.Id == id);

    public async Task<ContentItem?> GetSlotAsync(string ownerType, int ownerId, string slot) =>
        await _context.ContentItems.Include(c => c.StoredFile)
            .FirstOrDefaultAsync(c => c.OwnerType == ownerType && c.OwnerId == ownerId && c.Slot == slot);

    public async Task<IReadOnlyList<ContentItem>> GetSlotsForOwnersAsync(string ownerType, IReadOnlyCollection<int> ownerIds, string slot)
    {
        if (ownerIds.Count == 0) return Array.Empty<ContentItem>();

        return await _context.ContentItems.Include(c => c.StoredFile)
            .Where(c => c.OwnerType == ownerType && c.Slot == slot && ownerIds.Contains(c.OwnerId))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<ContentItem>> GetForOwnerAsync(string ownerType, int ownerId, bool includeUnpublished, bool includeArchived)
    {
        var query = _context.ContentItems.Include(c => c.StoredFile)
            .Where(c => c.OwnerType == ownerType && c.OwnerId == ownerId && c.Slot == null);

        if (!includeUnpublished) query = query.Where(c => c.PublishedAt != null);
        if (!includeArchived) query = query.Where(c => c.ArchivedAt == null);

        return await query.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Id).ToListAsync();
    }

    public async Task<(ContentItem Item, StoredFile? ReplacedFile)> UpsertFileSlotAsync(string ownerType, int ownerId, string slot, StoredFile file, ContentKind kind, string title)
    {
        var existing = await _context.ContentItems.Include(c => c.StoredFile)
            .FirstOrDefaultAsync(c => c.OwnerType == ownerType && c.OwnerId == ownerId && c.Slot == slot);

        // A replacement is a new row with a new Id, never an in-place update: the Id is the
        // file's URL, which browsers cache for a day (see ContentController) and which the
        // frontend watches to know when to reload the image. Reusing it kept showing the old one.
        var replaced = existing?.StoredFile;
        if (existing != null) _context.ContentItems.Remove(existing);
        if (replaced != null) _context.StoredFiles.Remove(replaced);

        var item = new ContentItem
        {
            OwnerType = ownerType,
            OwnerId = ownerId,
            Slot = slot,
            Kind = kind,
            Title = title,
            StoredFile = file,
            PublishedAt = DateTime.UtcNow
        };
        _context.ContentItems.Add(item);

        await _context.SaveChangesAsync();
        return (item, replaced);
    }

    public async Task<StoredFile?> DeleteSlotAsync(string ownerType, int ownerId, string slot)
    {
        var existing = await _context.ContentItems.Include(c => c.StoredFile)
            .FirstOrDefaultAsync(c => c.OwnerType == ownerType && c.OwnerId == ownerId && c.Slot == slot);
        if (existing == null) return null;

        var file = existing.StoredFile;
        _context.ContentItems.Remove(existing);
        if (file != null) _context.StoredFiles.Remove(file);
        await _context.SaveChangesAsync();

        return file;
    }
}
