using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AATS.Domain.Entities;
using AATS.Application.Common.Interfaces;
using AATS.Infrastructure.Persistence;

namespace AATS.API.Controllers
{
    public class TaxRecordController : ControllerBase
    {
        protected readonly ApplicationDbContext _context;
        protected readonly IRecordService _recordService;

        public TaxRecordController(ApplicationDbContext context, IRecordService recordService)
        {
            _context = context;
            _recordService = recordService;
        }

        protected async Task<List<TaxRecord>> GetTaxRecordsAsync(string taxType)
        {
            var list = await _context.TaxRecords
                .Where(r => r.TaxType.ToLower() == taxType.ToLower())
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            var recordIds = list.Select(r => r.Id).ToList();
            var docs = await _context.SourceDocuments
                .Where(d => recordIds.Contains(d.RecordId))
                .ToListAsync();

            var clientIds = list.Where(r => r.ClientId.HasValue).Select(r => r.ClientId!.Value).Distinct().ToList();
            var clientDocs = clientIds.Any()
                ? await _context.SourceDocuments.Where(d => clientIds.Contains(d.RecordId) && d.RecordType == "Client").ToListAsync()
                : new List<SourceDocument>();

            var usersDict = await _context.Users.ToDictionaryAsync(u => u.Id, u => u.Username ?? u.Email ?? "Admin");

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
                                RecordType = "Tax",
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
                if (r.CreatedBy.HasValue && usersDict.TryGetValue(r.CreatedBy.Value, out var uName))
                {
                    r.CreatedByName = uName;
                }
                else if (string.IsNullOrWhiteSpace(r.CreatedByName))
                {
                    r.CreatedByName = "Admin";
                }
            }

            return list;
        }

        protected async Task<TaxRecord?> GetTaxRecordByIdAsync(Guid id)
        {
            var item = await _context.TaxRecords.FirstOrDefaultAsync(r => r.Id == id);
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
                                RecordType = "Tax",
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

        protected async Task<TaxRecord> CreateTaxRecordAsync(string taxType, string prefix, TaxRecord record)
        {
            record.TaxType = taxType;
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

            _context.TaxRecords.Add(record);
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
                            RecordType = "Tax",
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
                            RecordType = "Tax",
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

            if (record.ClientId.HasValue && record.TotalPayment > 0)
            {
                await _recordService.UpdateClientBalanceAsync(record.ClientId.Value, record.TotalPayment);
            }

            return record;
        }
    }

    [Route("api/v1/Tax/vat")]
    [ApiController]
    public class VatFilingController : TaxRecordController
    {
        public VatFilingController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var items = await GetTaxRecordsAsync("vat");
            return Ok(new { success = true, data = new { items, totalCount = items.Count }, error = (object?)null });
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] TaxRecord record) => Ok(new { success = true, data = await CreateTaxRecordAsync("vat", "TAX-VAT", record) });

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] TaxRecord record)
        {
            var existing = await _context.TaxRecords.FindAsync(id);
            if (existing == null) return NotFound();
            record.Id = id;
            _context.Entry(existing).CurrentValues.SetValues(record);
            await _context.SaveChangesAsync();
            return Ok(new { success = true, data = existing });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var existing = await _context.TaxRecords.FindAsync(id);
            if (existing != null) { _context.TaxRecords.Remove(existing); await _context.SaveChangesAsync(); }
            return Ok(new { success = true });
        }
    }

    [Route("api/v1/Tax/cit")]
    [ApiController]
    public class CitFilingController : TaxRecordController
    {
        public CitFilingController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }
        [HttpGet] public async Task<IActionResult> GetAll() => Ok(new { success = true, data = new { items = await GetTaxRecordsAsync("cit") } });
        [HttpPost] public async Task<IActionResult> Create([FromBody] TaxRecord r) => Ok(new { success = true, data = await CreateTaxRecordAsync("cit", "TAX-CIT", r) });
    }

    [Route("api/v1/Tax/iit")]
    [ApiController]
    public class IitFilingController : TaxRecordController
    {
        public IitFilingController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }
        [HttpGet] public async Task<IActionResult> GetAll() => Ok(new { success = true, data = new { items = await GetTaxRecordsAsync("iit") } });
        [HttpPost] public async Task<IActionResult> Create([FromBody] TaxRecord r) => Ok(new { success = true, data = await CreateTaxRecordAsync("iit", "TAX-IIT", r) });
    }

    [Route("api/v1/Tax/sscl")]
    [ApiController]
    public class SsclFilingController : TaxRecordController
    {
        public SsclFilingController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }
        [HttpGet] public async Task<IActionResult> GetAll() => Ok(new { success = true, data = new { items = await GetTaxRecordsAsync("sscl") } });
        [HttpPost] public async Task<IActionResult> Create([FromBody] TaxRecord r) => Ok(new { success = true, data = await CreateTaxRecordAsync("sscl", "TAX-SSC", r) });
    }

    [Route("api/v1/Tax/wht")]
    [ApiController]
    public class WhtFilingController : TaxRecordController
    {
        public WhtFilingController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }
        [HttpGet] public async Task<IActionResult> GetAll() => Ok(new { success = true, data = new { items = await GetTaxRecordsAsync("wht") } });
        [HttpPost] public async Task<IActionResult> Create([FromBody] TaxRecord r) => Ok(new { success = true, data = await CreateTaxRecordAsync("wht", "TAX-WHT", r) });
    }

    [Route("api/v1/Tax/filings")]
    [ApiController]
    public class TaxFilingsController : TaxRecordController
    {
        public TaxFilingsController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }
        [HttpGet] public async Task<IActionResult> GetAll() => Ok(new { success = true, data = new { items = await GetTaxRecordsAsync("filings") } });
        [HttpPost] public async Task<IActionResult> Create([FromBody] TaxRecord r) => Ok(new { success = true, data = await CreateTaxRecordAsync("filings", "TAX-FIL", r) });
    }

    [Route("api/v1/Tax/records")]
    [ApiController]
    public class TaxAccountRecordsController : TaxRecordController
    {
        public TaxAccountRecordsController(ApplicationDbContext context, IRecordService recordService) : base(context, recordService) { }
        [HttpGet] public async Task<IActionResult> GetAll() => Ok(new { success = true, data = new { items = await GetTaxRecordsAsync("records") } });
        [HttpGet("{id}")] public async Task<IActionResult> GetById(Guid id) { var item = await GetTaxRecordByIdAsync(id); return item != null ? Ok(new { success = true, data = item }) : NotFound(); }
        [HttpPost] public async Task<IActionResult> Create([FromBody] TaxRecord r) => Ok(new { success = true, data = await CreateTaxRecordAsync("records", "TAX-ACC", r) });
    }
}
