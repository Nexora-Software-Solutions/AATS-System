using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AATS.Domain.Entities;
using AATS.Application.Common.Interfaces;
using AATS.Infrastructure.Persistence;

namespace AATS.API.Controllers
{
    public class AuditRecordController : ControllerBase
    {
        protected readonly ApplicationDbContext _context;
        protected readonly IRecordService _recordService;

        public AuditRecordController(ApplicationDbContext context, IRecordService recordService)
        {
            _context = context;
            _recordService = recordService;
        }

        protected async Task<List<AuditRecord>> GetRecordsByCategoryAsync(string category, bool enrich = true)
        {
            var query = _context.AuditRecords.Where(r => r.Category.ToLower() == category.ToLower());
            var list = await query.OrderByDescending(r => r.CreatedAt).ToListAsync();

            var usersDict = await _context.Users.ToDictionaryAsync(u => u.Id, u => u.Username ?? u.Email ?? "Admin");
            foreach (var r in list)
            {
                if (r.CreatedBy.HasValue && usersDict.TryGetValue(r.CreatedBy.Value, out var uName))
                {
                    r.CreatedByName = uName;
                }
                else if (string.IsNullOrWhiteSpace(r.CreatedByName))
                {
                    r.CreatedByName = "Admin";
                }
            }

            if (enrich)
            {
                var recordIds = list.Select(r => r.Id).ToList();
                var docs = await _context.SourceDocuments
                    .Where(d => recordIds.Contains(d.RecordId))
                    .ToListAsync();

                var clientIds = list.Where(r => r.ClientId.HasValue).Select(r => r.ClientId!.Value).Distinct().ToList();
                var clientDocs = clientIds.Any()
                    ? await _context.SourceDocuments.Where(d => clientIds.Contains(d.RecordId) && d.RecordType == "Client").ToListAsync()
                    : new List<SourceDocument>();

                foreach (var r in list)
                {
                    var recordDocs = docs.Where(d => d.RecordId == r.Id).ToList();
                    if (r.ClientId.HasValue)
                    {
                        var cDocs = clientDocs.Where(d => d.RecordId == r.ClientId.Value).ToList();
                        foreach (var cd in cDocs)
                        {
                            if (!recordDocs.Any(d => (!string.IsNullOrEmpty(d.Url) && d.Url == cd.Url) || (!string.IsNullOrEmpty(d.FileName) && d.FileName == cd.FileName)))
                            {
                                string mappedDesc = cd.AttachmentCategory switch
                                {
                                    "BR" => "BR",
                                    "Form01" => "Form 01",
                                    "ArticleOfAssociation" => "Article of Association",
                                    "TIN" => "TIN",
                                    "NIC" => "NIC",
                                    _ => cd.Description ?? cd.AttachmentCategory ?? "Attachment"
                                };

                                recordDocs.Add(new SourceDocument
                                {
                                    Id = cd.Id,
                                    RecordId = r.Id,
                                    RecordType = "Audit",
                                    FileName = cd.FileName,
                                    Url = cd.Url,
                                    Description = mappedDesc,
                                    AttachmentCategory = cd.AttachmentCategory,
                                    FileSize = cd.FileSize,
                                    FileType = cd.FileType,
                                    CreatedAt = cd.CreatedAt
                                });
                            }
                        }
                    }
                    r.SourceDocuments = recordDocs;
                }
            }

            return list;
        }

        protected async Task<AuditRecord?> GetRecordByIdAsync(Guid id)
        {
            var item = await _context.AuditRecords.FirstOrDefaultAsync(r => r.Id == id);
            if (item != null)
            {
                var recordDocs = await _context.SourceDocuments.Where(d => d.RecordId == id).ToListAsync();
                if (item.ClientId.HasValue)
                {
                    var clientDocs = await _context.SourceDocuments
                        .Where(d => d.RecordId == item.ClientId.Value && d.RecordType == "Client")
                        .ToListAsync();

                    foreach (var cd in clientDocs)
                    {
                        if (!recordDocs.Any(d => (!string.IsNullOrEmpty(d.Url) && d.Url == cd.Url) || (!string.IsNullOrEmpty(d.FileName) && d.FileName == cd.FileName)))
                        {
                            string mappedDesc = cd.AttachmentCategory switch
                            {
                                "BR" => "BR",
                                "Form01" => "Form 01",
                                "ArticleOfAssociation" => "Article of Association",
                                "TIN" => "TIN",
                                "NIC" => "NIC",
                                _ => cd.Description ?? cd.AttachmentCategory ?? "Attachment"
                            };

                            recordDocs.Add(new SourceDocument
                            {
                                Id = cd.Id,
                                RecordId = item.Id,
                                RecordType = "Audit",
                                FileName = cd.FileName,
                                Url = cd.Url,
                                Description = mappedDesc,
                                AttachmentCategory = cd.AttachmentCategory,
                                FileSize = cd.FileSize,
                                FileType = cd.FileType,
                                CreatedAt = cd.CreatedAt
                            });
                        }
                    }
                }
                item.SourceDocuments = recordDocs;
            }
            return item;
        }

        protected async Task<AuditRecord?> CreateRecordAsync(string category, string prefix, AuditRecord record)
        {
            record.Category = category;
            if (string.IsNullOrEmpty(record.RecordCode))
            {
                record.RecordCode = await _recordService.GenerateRecordCodeAsync(prefix);
            }

            if (string.IsNullOrWhiteSpace(record.CreatedByName))
            {
                var userIdClaim = User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (!string.IsNullOrEmpty(userIdClaim) && Guid.TryParse(userIdClaim, out var userId))
                {
                    record.CreatedBy = userId;
                    var u = await _context.Users.FindAsync(userId);
                    record.CreatedByName = u?.Username ?? u?.Email ?? "Admin";
                }
                else
                {
                    record.CreatedByName = "Admin";
                }
            }

            _context.AuditRecords.Add(record);
            await _context.SaveChangesAsync();

            if (record.SourceDocuments != null && record.SourceDocuments.Any())
            {
                foreach (var doc in record.SourceDocuments)
                {
                    if (!string.IsNullOrWhiteSpace(doc.FileName) || !string.IsNullOrWhiteSpace(doc.Url))
                    {
                        _context.SourceDocuments.Add(new SourceDocument
                        {
                            RecordId = record.Id,
                            RecordType = "Audit",
                            FileName = !string.IsNullOrWhiteSpace(doc.FileName) ? doc.FileName : System.IO.Path.GetFileName(doc.Url ?? "document"),
                            Url = doc.Url ?? string.Empty,
                            Description = doc.Description ?? "Attachment",
                            AttachmentCategory = doc.AttachmentCategory
                        });
                    }
                }
                await _context.SaveChangesAsync();
            }

            if (record.ClientId.HasValue)
            {
                var clientDocs = await _context.SourceDocuments
                    .Where(d => d.RecordId == record.ClientId.Value && d.RecordType == "Client")
                    .ToListAsync();

                var existingDocs = await _context.SourceDocuments
                    .Where(d => d.RecordId == record.Id)
                    .ToListAsync();

                foreach (var cd in clientDocs)
                {
                    bool alreadyAdded = existingDocs.Any(d => (!string.IsNullOrEmpty(d.Url) && d.Url == cd.Url) || (!string.IsNullOrEmpty(d.FileName) && d.FileName == cd.FileName));
                    if (!alreadyAdded)
                    {
                        string mappedDesc = cd.AttachmentCategory switch
                        {
                            "BR" => "BR",
                            "Form01" => "Form 01",
                            "ArticleOfAssociation" => "Article of Association",
                            "TIN" => "TIN",
                            "NIC" => "NIC",
                            _ => cd.Description ?? cd.AttachmentCategory ?? "Attachment"
                        };

                        _context.SourceDocuments.Add(new SourceDocument
                        {
                            RecordId = record.Id,
                            RecordType = "Audit",
                            FileName = cd.FileName,
                            Url = cd.Url,
                            Description = mappedDesc,
                            AttachmentCategory = cd.AttachmentCategory,
                            FileSize = cd.FileSize,
                            FileType = cd.FileType
                        });
                    }
                }
                await _context.SaveChangesAsync();
            }

            record.SourceDocuments = await _context.SourceDocuments.Where(d => d.RecordId == record.Id).ToListAsync();

            if (record.ClientId.HasValue && record.TotalPayment > 0 && record.PaymentStatus != "Paid")
            {
                await _recordService.UpdateClientBalanceAsync(record.ClientId.Value, record.TotalPayment - record.PartialAmount);
            }

            return record;
        }

        protected async Task<AuditRecord?> UpdateRecordAsync(Guid id, AuditRecord record)
        {
            var existing = await _context.AuditRecords.FindAsync(id);
            if (existing == null) return null;

            record.Id = id;
            _context.Entry(existing).CurrentValues.SetValues(record);
            await _context.SaveChangesAsync();

            var existingDocs = await _context.SourceDocuments
                .Where(d => d.RecordId == id)
                .ToListAsync();

            if (existingDocs.Any())
            {
                _context.SourceDocuments.RemoveRange(existingDocs);
            }

            if (record.SourceDocuments != null && record.SourceDocuments.Any())
            {
                foreach (var doc in record.SourceDocuments)
                {
                    if (!string.IsNullOrWhiteSpace(doc.FileName) || !string.IsNullOrWhiteSpace(doc.Url))
                    {
                        _context.SourceDocuments.Add(new SourceDocument
                        {
                            RecordId = id,
                            RecordType = "Audit",
                            FileName = !string.IsNullOrWhiteSpace(doc.FileName) ? doc.FileName : System.IO.Path.GetFileName(doc.Url ?? "document"),
                            Url = doc.Url ?? string.Empty,
                            Description = doc.Description ?? "Attachment",
                            AttachmentCategory = doc.AttachmentCategory
                        });
                    }
                }
                await _context.SaveChangesAsync();
            }

            existing.SourceDocuments = record.SourceDocuments ?? new List<SourceDocument>();
            return existing;
        }
    }

    [Route("api/v1/Audit/assurance")]
    [ApiController]
    public class AuditAssuranceController : AuditRecordController
    {
        public AuditAssuranceController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] bool enrich = true)
        {
            var items = await GetRecordsByCategoryAsync("Assurance", enrich);
            return Ok(new { success = true, data = new { items, totalCount = items.Count }, error = (object?)null });
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var item = await GetRecordByIdAsync(id);
            if (item != null)
            {
                return Ok(new { success = true, data = item });
            }
            return NotFound();
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] AuditRecord record)
        {
            var created = await CreateRecordAsync("Assurance", "AUD-ASR", record);
            return Ok(new { success = true, data = created });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] AuditRecord record)
        {
            var updated = await UpdateRecordAsync(id, record);
            if (updated == null) return NotFound();
            return Ok(new { success = true, data = updated });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var existing = await _context.AuditRecords.FindAsync(id);
            if (existing != null)
            {
                _context.AuditRecords.Remove(existing);
                await _context.SaveChangesAsync();
            }
            return Ok(new { success = true });
        }
    }

    [Route("api/v1/Audit/forensic")]
    [ApiController]
    public class ForensicAuditController : AuditRecordController
    {
        public ForensicAuditController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] bool enrich = true)
        {
            var items = await GetRecordsByCategoryAsync("Forensic Audit", enrich);
            return Ok(new { success = true, data = new { items, totalCount = items.Count }, error = (object?)null });
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var item = await GetRecordByIdAsync(id);
            if (item != null)
            {
                return Ok(new { success = true, data = item });
            }
            return NotFound();
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] AuditRecord record)
        {
            var created = await CreateRecordAsync("Forensic Audit", "AUD-FOR", record);
            return Ok(new { success = true, data = created });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] AuditRecord record)
        {
            var updated = await UpdateRecordAsync(id, record);
            if (updated == null) return NotFound();
            return Ok(new { success = true, data = updated });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var existing = await _context.AuditRecords.FindAsync(id);
            if (existing != null) { _context.AuditRecords.Remove(existing); await _context.SaveChangesAsync(); }
            return Ok(new { success = true });
        }
    }

    [Route("api/v1/Audit/internal")]
    [ApiController]
    public class InternalAuditController : AuditRecordController
    {
        public InternalAuditController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] bool enrich = true)
        {
            var items = await GetRecordsByCategoryAsync("Internal Audit", enrich);
            return Ok(new { success = true, data = new { items, totalCount = items.Count }, error = (object?)null });
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var item = await GetRecordByIdAsync(id);
            if (item != null)
            {
                return Ok(new { success = true, data = item });
            }
            return NotFound();
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] AuditRecord record)
        {
            var created = await CreateRecordAsync("Internal Audit", "AUD-INT", record);
            return Ok(new { success = true, data = created });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] AuditRecord record)
        {
            var updated = await UpdateRecordAsync(id, record);
            if (updated == null) return NotFound();
            return Ok(new { success = true, data = updated });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var existing = await _context.AuditRecords.FindAsync(id);
            if (existing != null) { _context.AuditRecords.Remove(existing); await _context.SaveChangesAsync(); }
            return Ok(new { success = true });
        }
    }

    [Route("api/v1/Audit/internal-control")]
    [ApiController]
    public class InternalControlController : AuditRecordController
    {
        public InternalControlController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] bool enrich = true)
        {
            var items = await GetRecordsByCategoryAsync("Internal Control", enrich);
            return Ok(new { success = true, data = new { items, totalCount = items.Count }, error = (object?)null });
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var item = await GetRecordByIdAsync(id);
            if (item != null)
            {
                return Ok(new { success = true, data = item });
            }
            return NotFound();
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] AuditRecord record)
        {
            var created = await CreateRecordAsync("Internal Control", "AUD-CTL", record);
            return Ok(new { success = true, data = created });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] AuditRecord record)
        {
            var updated = await UpdateRecordAsync(id, record);
            if (updated == null) return NotFound();
            return Ok(new { success = true, data = updated });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var existing = await _context.AuditRecords.FindAsync(id);
            if (existing != null) { _context.AuditRecords.Remove(existing); await _context.SaveChangesAsync(); }
            return Ok(new { success = true });
        }
    }

    [Route("api/v1/Audit/management-accounts")]
    [ApiController]
    public class ManagementAccountController : AuditRecordController
    {
        public ManagementAccountController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] bool enrich = true)
        {
            var items = await GetRecordsByCategoryAsync("Management Accounting", enrich);
            return Ok(new { success = true, data = new { items, totalCount = items.Count }, error = (object?)null });
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var item = await GetRecordByIdAsync(id);
            if (item != null)
            {
                return Ok(new { success = true, data = item });
            }
            return NotFound();
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] AuditRecord record)
        {
            var created = await CreateRecordAsync("Management Accounting", "AUD-MGT", record);
            return Ok(new { success = true, data = created });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] AuditRecord record)
        {
            var updated = await UpdateRecordAsync(id, record);
            if (updated == null) return NotFound();
            return Ok(new { success = true, data = updated });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var existing = await _context.AuditRecords.FindAsync(id);
            if (existing != null) { _context.AuditRecords.Remove(existing); await _context.SaveChangesAsync(); }
            return Ok(new { success = true });
        }
    }

    [Route("api/v1/Audit/others")]
    [ApiController]
    public class AuditOthersController : AuditRecordController
    {
        public AuditOthersController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] bool enrich = true)
        {
            var items = await GetRecordsByCategoryAsync("Others", enrich);
            return Ok(new { success = true, data = new { items, totalCount = items.Count }, error = (object?)null });
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var item = await GetRecordByIdAsync(id);
            if (item != null)
            {
                return Ok(new { success = true, data = item });
            }
            return NotFound();
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] AuditRecord record)
        {
            var created = await CreateRecordAsync("Others", "AUD-OTH", record);
            return Ok(new { success = true, data = created });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] AuditRecord record)
        {
            var updated = await UpdateRecordAsync(id, record);
            if (updated == null) return NotFound();
            return Ok(new { success = true, data = updated });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var existing = await _context.AuditRecords.FindAsync(id);
            if (existing != null) { _context.AuditRecords.Remove(existing); await _context.SaveChangesAsync(); }
            return Ok(new { success = true });
        }
    }
}
