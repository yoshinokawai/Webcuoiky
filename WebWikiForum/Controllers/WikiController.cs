using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WebWikiForum.Data;
using WebWikiForum.Services;
using WebWikiForum.ViewModels;
using WebWikiForum.Models;
using System.Linq;

namespace WebWikiForum.Controllers
{
    public class WikiController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IFileService _fileService;
        private readonly IActivityService _activityService;
        private readonly ILogger<WikiController> _logger;

        public WikiController(ApplicationDbContext context, IFileService fileService, IActivityService activityService, ILogger<WikiController> logger)
        {
            _context = context;
            _fileService = fileService;
            _activityService = activityService;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> VirtualEvents(string? type)
        {
            var query = _context.News.AsQueryable();

            if (!string.IsNullOrEmpty(type) && type != "all")
            {
                query = query.Where(n => n.Type == type);
            }

            var events = await query.OrderByDescending(n => n.PublishDate).ToListAsync();
            ViewData["CurrentType"] = type ?? "all";
            
            return View(events);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public IActionResult CreateEvent()
        {
            return View();
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> CreateEvent(NewsViewModel model, IFormFile? imageFile)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    string? imageUrl = null;
                    if (imageFile != null && imageFile.Length > 0)
                    {
                        imageUrl = await _fileService.UploadImageAsync(imageFile, "news");
                    }

                    if (string.IsNullOrEmpty(imageUrl)) {
                        imageUrl = "https://images.unsplash.com/photo-1620641788421-7a1c342ea42e?w=800&auto=format&fit=crop"; // Ảnh mặc định
                    }

                    var news = new News
                    {
                        Title = model.Title,
                        Type = model.Type,
                        Content = model.Content,
                        Author = model.Author,
                        IsFeatured = model.IsFeatured,
                        ImageUrl = imageUrl,
                        PublishDate = DateTime.Now,
                        SourceUrl = model.SourceUrl
                    };

                    _context.News.Add(news);
                    await _context.SaveChangesAsync();

                    await _activityService.LogActivityAsync(news.Title, news.Content, "Article", "Created", news.Author, "/Wiki/VirtualEvents", "New Event");

                    TempData["SuccessMessage"] = "Event/News added successfully!";
                    return RedirectToAction("VirtualEvents");
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "Database error while creating news/event {Title}", model.Title);
                    ModelState.AddModelError("", "Không thể lưu tin tức/sự kiện vào cơ sở dữ liệu. Vui lòng thử lại.");
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError("", "Error: " + ex.Message);
                }
            }
            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> EditEvent(int id)
        {
            var news = await _context.News.FindAsync(id);
            if (news == null) return NotFound();

            var model = new NewsViewModel
            {
                Title = news.Title,
                Type = news.Type,
                Content = news.Content,
                Author = news.Author,
                IsFeatured = news.IsFeatured,
                CurrentImageUrl = news.ImageUrl,
                SourceUrl = news.SourceUrl
            };

            ViewBag.Id = id;
            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> EditEvent(int id, NewsViewModel model, IFormFile? imageFile)
        {
            if (ModelState.IsValid)
            {
                var news = await _context.News.FindAsync(id);
                if (news == null) return NotFound();

                try
                {
                    if (imageFile != null && imageFile.Length > 0)
                    {
                        // Xóa ảnh cũ nếu đang ở Cloudinary (không phải link unsplash mặc định)
                        if (!string.IsNullOrEmpty(news.ImageUrl) && news.ImageUrl.Contains("res.cloudinary.com"))
                        {
                            var fileName = Path.GetFileName(news.ImageUrl);
                            if (!string.IsNullOrEmpty(fileName))
                            {
                                _fileService.DeleteFile(fileName, "news");
                            }
                        }
                        news.ImageUrl = await _fileService.UploadImageAsync(imageFile, "news");
                    }

                    news.Title = model.Title;
                    news.Type = model.Type;
                    news.Content = model.Content;
                    news.Author = model.Author;
                    news.IsFeatured = model.IsFeatured;
                    news.SourceUrl = model.SourceUrl;

                    _context.Update(news);
                    await _context.SaveChangesAsync();

                    await _activityService.LogActivityAsync(news.Title, news.Content, "Article", "Updated", news.Author, "/Wiki/VirtualEvents", "Updated Event");

                    TempData["SuccessMessage"] = "Event updated successfully!";
                    return RedirectToAction("VirtualEvents");
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "Database error while updating news/event {NewsId}", id);
                    ModelState.AddModelError("", "Không thể cập nhật tin tức/sự kiện vào cơ sở dữ liệu. Vui lòng thử lại.");
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError("", "Error: " + ex.Message);
                }
            }
            ViewBag.Id = id;
            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> DeleteEvent(int id)
        {
            var news = await _context.News.FindAsync(id);
            if (news == null) return NotFound();

            try
            {
                if (!string.IsNullOrEmpty(news.ImageUrl) && news.ImageUrl.Contains("res.cloudinary.com"))
                {
                    var fileName = Path.GetFileName(news.ImageUrl);
                    if (!string.IsNullOrEmpty(fileName))
                    {
                        _fileService.DeleteFile(fileName, "news");
                    }
                }
                _context.News.Remove(news);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Event deleted.";
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while deleting news/event {NewsId}", id);
                TempData["ErrorMessage"] = "Không thể xóa tin tức/sự kiện do lỗi cơ sở dữ liệu.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "Error: " + ex.Message;
            }
            return RedirectToAction("VirtualEvents");
        }

        public async Task<IActionResult> Agencies(string? searchTerm, string? region, string? focus)
        {
            var agencies = _context.Agencies.AsQueryable();

            if (!string.IsNullOrEmpty(searchTerm))
            {
                agencies = agencies.Where(a =>
                    EF.Functions.ILike(a.Name, $"%{searchTerm}%") ||
                    EF.Functions.ILike(a.Description ?? string.Empty, $"%{searchTerm}%"));
            }

            if (!string.IsNullOrEmpty(region) && region != "all")
            {
                agencies = agencies.Where(a => a.Region == region);
            }

            if (!string.IsNullOrEmpty(focus) && focus != "all")
            {
                agencies = agencies.Where(a => EF.Functions.ILike(a.Focus ?? string.Empty, $"%{focus}%"));
            }

            ViewData["SearchTerm"] = searchTerm;
            ViewData["Region"] = region;
            ViewData["Focus"] = focus;

            return View(await agencies.ToListAsync());
        }

        public async Task<IActionResult> Independent(string? searchTerm, string? region, string? language, string? tag)
        {
            var vtubers = _context.Vtubers.Where(v => v.IsIndependent && (v.Status == "Approved" || v.Status == "Active")).AsQueryable();

            if (!string.IsNullOrEmpty(searchTerm))
            {
                vtubers = vtubers.Where(v =>
                    EF.Functions.ILike(v.Name, $"%{searchTerm}%") ||
                    EF.Functions.ILike(v.Lore ?? string.Empty, $"%{searchTerm}%"));
            }

            if (!string.IsNullOrEmpty(region) && region != "all")
            {
                vtubers = vtubers.Where(v => v.Region == region);
            }

            if (!string.IsNullOrEmpty(language) && language != "all")
            {
                vtubers = vtubers.Where(v => EF.Functions.ILike(v.Language ?? string.Empty, $"%{language}%"));
            }

            if (!string.IsNullOrEmpty(tag))
            {
                vtubers = vtubers.Where(v => EF.Functions.ILike(v.Tags ?? string.Empty, $"%{tag}%"));
            }

            ViewData["SearchTerm"] = searchTerm;
            ViewData["Region"] = region;
            ViewData["Language"] = language;
            ViewData["Tag"] = tag;

            return View(await vtubers.ToListAsync());
        }
        public IActionResult Translation()
        {
            return View();
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            ViewBag.Agencies = await _context.Agencies.ToListAsync();
            return View();
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> Create(VtuberViewModel model, IFormFile? avatarFile, IFormFile? coverImageFile, IFormFile? newSongVideoFile)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    string? fileName = null;
                    if (avatarFile != null && avatarFile.Length > 0)
                    {
                        fileName = await _fileService.UploadImageAsync(avatarFile, "vtubers");
                    }
                    
                    if (string.IsNullOrEmpty(fileName)) {
                        fileName = "https://images.unsplash.com/photo-1620641788421-7a1c342ea42e?w=800&auto=format&fit=crop"; // Ảnh mặc định
                    }

                        string? coverFileName = null;
                        if (coverImageFile != null && coverImageFile.Length > 0)
                        {
                            coverFileName = await _fileService.UploadImageAsync(coverImageFile, "vtubers");
                        }

                        string? newSongVideoUrl = null;
                        if (newSongVideoFile != null && newSongVideoFile.Length > 0)
                        {
                            newSongVideoUrl = await _fileService.UploadVideoAsync(newSongVideoFile, "vtubers/songs");
                        }
                        else if (!string.IsNullOrEmpty(model.NewSongVideoUrl))
                        {
                            newSongVideoUrl = model.NewSongVideoUrl;
                        }

                        var vtuber = new Vtuber
                        {
                            Name = model.Name,
                            Age = model.Age,
                            DebutDate = model.DebutDate,
                            Birthday = model.Birthday,
                            Lore = model.Lore,
                            AvatarUrl = fileName,
                            CoverImageUrl = coverFileName,
                            AgencyId = model.AgencyId,
                            IsIndependent = model.AgencyId == null,
                            Region = model.Region,
                            Language = model.Language,
                            Tags = model.Tags,
                            YoutubeUrl = model.YoutubeUrl,
                            IntroVideoUrl = model.IntroVideoUrl,
                            NewSongTitle = model.NewSongTitle,
                            NewSongVideoUrl = newSongVideoUrl,
                        Status = "Approved" // Tự động duyệt cho mục đích demo
                    };

                    _context.Add(vtuber);
                    await _context.SaveChangesAsync();
                    
                    await _activityService.LogActivityAsync(vtuber.Name, vtuber.Lore, "Article", "Created", User.Identity?.Name ?? "Admin", $"/Wiki/Details/{vtuber.Id}", "New VTuber");
                    
                    TempData["SuccessMessage"] = $"VTuber '{vtuber.Name}' has been created successfully!";
                    return RedirectToAction("Dashboard", "Admin");
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "Database error while creating VTuber {Name}", model.Name);
                    ModelState.AddModelError("", "Không thể lưu VTuber vào cơ sở dữ liệu. Kiểm tra Agency đã chọn và thử lại.");
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError("", $"Error saving VTuber: {ex.InnerException?.Message ?? ex.Message}");
                }
            }
            ViewBag.Agencies = await _context.Agencies.ToListAsync();
            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> EditAgency(int id)
        {
            var agency = await _context.Agencies.FindAsync(id);
            if (agency == null) return NotFound();

            var model = new AgencyViewModel
            {
                Name = agency.Name,
                Region = agency.Region,
                Focus = agency.Focus,
                Description = agency.Description,
                TalentCount = agency.TalentCount,
                WebsiteUrl = agency.WebsiteUrl,
                YoutubeUrl = agency.YoutubeUrl,
                TwitterUrl = agency.TwitterUrl,
                IntroVideoUrl = agency.IntroVideoUrl
            };

            ViewBag.CurrentLogo = agency.LogoUrl;
            ViewBag.CurrentCover = agency.CoverImageUrl;
            ViewBag.Id = agency.Id;
            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> EditAgency(int id, AgencyViewModel model, IFormFile? logoFile, IFormFile? coverImageFile)
        {
            if (ModelState.IsValid)
            {
                var agency = await _context.Agencies.FindAsync(id);
                if (agency == null) return NotFound();

                try
                {
                    if (logoFile != null && logoFile.Length > 0)
                    {
                        // Xóa logo cũ nếu tồn tại
                        if (!string.IsNullOrEmpty(agency.LogoUrl))
                        {
                            var oldFileName = Path.GetFileName(agency.LogoUrl);
                            if (!string.IsNullOrEmpty(oldFileName))
                            {
                                _fileService.DeleteFile(oldFileName, "agencies");
                            }
                        }

                        // Upload logo mới
                        string? fileName = await _fileService.UploadImageAsync(logoFile, "agencies");
                        if (!string.IsNullOrEmpty(fileName))
                        {
                            agency.LogoUrl = fileName;
                        }
                    }

                    if (coverImageFile != null && coverImageFile.Length > 0)
                    {
                        if (!string.IsNullOrEmpty(agency.CoverImageUrl))
                        {
                            var oldCoverName = Path.GetFileName(agency.CoverImageUrl);
                            if (!string.IsNullOrEmpty(oldCoverName)) _fileService.DeleteFile(oldCoverName, "agencies");
                        }
                        string? coverFileName = await _fileService.UploadImageAsync(coverImageFile, "agencies");
                        if (!string.IsNullOrEmpty(coverFileName)) agency.CoverImageUrl = coverFileName;
                    }

                    agency.Name = model.Name;
                    agency.Region = model.Region;
                    agency.Focus = model.Focus;
                    agency.Description = model.Description;
                    agency.TalentCount = model.TalentCount;
                    agency.WebsiteUrl = model.WebsiteUrl;
                    agency.YoutubeUrl = model.YoutubeUrl;
                    agency.TwitterUrl = model.TwitterUrl;
                    agency.IntroVideoUrl = model.IntroVideoUrl;

                    _context.Update(agency);
                    await _context.SaveChangesAsync();

                    TempData["SuccessMessage"] = $"Agency '{agency.Name}' updated successfully!";
                    return RedirectToAction("AgencyDetails", new { id = agency.Id });
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "Database error while updating agency {AgencyId}", id);
                    ModelState.AddModelError("", "Không thể cập nhật agency vào cơ sở dữ liệu. Vui lòng thử lại.");
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError("", $"Error updating Agency: {ex.Message}");
                }
            }

            ViewBag.CurrentLogo = (await _context.Agencies.FindAsync(id))?.LogoUrl;
            ViewBag.Id = id;
            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public IActionResult CreateAgency()
        {
            return View();
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> CreateAgency(AgencyViewModel model, IFormFile logoFile, IFormFile? coverImageFile)
        {
            if (!ModelState.IsValid)
            {
                var validationErrors = ModelState
                    .Where(entry => entry.Value?.Errors.Count > 0)
                    .SelectMany(entry => entry.Value!.Errors.Select(error => $"{entry.Key}: {error.ErrorMessage}"))
                    .ToArray();
                _logger.LogWarning("CreateAgency validation failed: {ValidationErrors}", string.Join("; ", validationErrors));
            }

            if (ModelState.IsValid)
            {
                try
                {
                    string? fileName = null;
                    if (logoFile != null && logoFile.Length > 0)
                    {
                        fileName = await _fileService.UploadImageAsync(logoFile, "agencies");
                    }
                    
                    if (string.IsNullOrEmpty(fileName)) {
                        fileName = "https://images.unsplash.com/photo-1620641788421-7a1c342ea42e?w=800&auto=format&fit=crop"; // Logo mặc định
                    }

                    string? coverFileName = null;
                    if (coverImageFile != null && coverImageFile.Length > 0)
                    {
                        coverFileName = await _fileService.UploadImageAsync(coverImageFile, "agencies");
                    }

                    var agency = new Agency
                    {
                        Name = model.Name,
                        Region = model.Region,
                        Focus = model.Focus,
                        Description = model.Description,
                        TalentCount = model.TalentCount,
                        WebsiteUrl = model.WebsiteUrl,
                        YoutubeUrl = model.YoutubeUrl,
                        TwitterUrl = model.TwitterUrl,
                        LogoUrl = fileName,
                        CoverImageUrl = coverFileName,
                        IntroVideoUrl = model.IntroVideoUrl
                    };

                    _context.Add(agency);
                    await _context.SaveChangesAsync();

                    await _activityService.LogActivityAsync(agency.Name, agency.Description, "Article", "Created", User.Identity?.Name ?? "Admin", $"/Wiki/AgencyDetails/{agency.Id}", "New Agency");

                    TempData["SuccessMessage"] = $"Agency '{agency.Name}' has been created successfully!";
                    return RedirectToAction("Agencies");
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "Database error while creating agency {Name}", model.Name);
                    ModelState.AddModelError("", "Không thể lưu agency vào cơ sở dữ liệu. Vui lòng thử lại.");
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError("", $"Error saving Agency: {ex.InnerException?.Message ?? ex.Message}");
                }
            }
            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> DeleteAgency(int id)
        {
            var agency = await _context.Agencies.FindAsync(id);
            if (agency == null) return NotFound();

            try {
                var relatedVtubers = await _context.Vtubers.Where(v => v.AgencyId == id).ToListAsync();
                foreach (var vtuber in relatedVtubers) {
                    vtuber.AgencyId = null;
                    vtuber.IsIndependent = true;
                }
                
                if (!string.IsNullOrEmpty(agency.LogoUrl)) {
                    var fileName = Path.GetFileName(agency.LogoUrl);
                    if (!string.IsNullOrEmpty(fileName))
                    {
                        _fileService.DeleteFile(fileName, "agencies");
                    }
                }

                _context.Agencies.Remove(agency);
                await _context.SaveChangesAsync();

                await _activityService.LogActivityAsync(agency.Name, agency.Description, "Article", "Deleted", User.Identity?.Name ?? "Admin", "/Wiki/Agencies", "Agency Deleted");
                TempData["SuccessMessage"] = $"Agency '{agency.Name}' deleted.";
            } catch (DbUpdateException ex) {
                _logger.LogError(ex, "Database error while deleting agency {AgencyId}", id);
                TempData["ErrorMessage"] = "Không thể xóa agency do lỗi cơ sở dữ liệu.";
            } catch (Exception ex) {
                TempData["ErrorMessage"] = "Error deleting: " + ex.Message;
            }
            return RedirectToAction("Agencies");
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            var vtuber = await _context.Vtubers.FindAsync(id);
            if (vtuber == null) return NotFound();

            try
            {
                // Xóa file ảnh nếu tồn tại
                if (!string.IsNullOrEmpty(vtuber.AvatarUrl))
                {
                    var fileName = Path.GetFileName(vtuber.AvatarUrl);
                    if (!string.IsNullOrEmpty(fileName))
                    {
                        _fileService.DeleteFile(fileName, "vtubers");
                    }
                }

                _context.Vtubers.Remove(vtuber);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"VTuber '{vtuber.Name}' has been deleted.";
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while deleting VTuber {VtuberId}", id);
                TempData["ErrorMessage"] = "Không thể xóa VTuber do lỗi cơ sở dữ liệu.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "Error deleting VTuber: " + ex.Message;
            }

            return RedirectToAction("Dashboard", "Admin");
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var vtuber = await _context.Vtubers.FindAsync(id);
            if (vtuber == null) return NotFound();

            var model = new VtuberViewModel
            {
                Name = vtuber.Name,
                Age = vtuber.Age,
                DebutDate = vtuber.DebutDate,
                Birthday = vtuber.Birthday,
                Lore = vtuber.Lore,
                AgencyId = vtuber.AgencyId,
                Region = vtuber.Region,
                Language = vtuber.Language,
                Tags = vtuber.Tags,
                YoutubeUrl = vtuber.YoutubeUrl,
                IntroVideoUrl = vtuber.IntroVideoUrl,
                NewSongTitle = vtuber.NewSongTitle,
                NewSongVideoUrl = vtuber.NewSongVideoUrl
            };

            ViewBag.Agencies = await _context.Agencies.ToListAsync();
            ViewBag.CurrentAvatar = vtuber.AvatarUrl;
            ViewBag.CurrentCover = vtuber.CoverImageUrl;
            ViewBag.CurrentNewSongVideo = vtuber.NewSongVideoUrl;
            ViewBag.Id = vtuber.Id;
            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> Edit(int id, VtuberViewModel model, IFormFile? avatarFile, IFormFile? coverImageFile, IFormFile? newSongVideoFile)
        {
            if (ModelState.IsValid)
            {
                var vtuber = await _context.Vtubers.FindAsync(id);
                if (vtuber == null) return NotFound();

                try
                {
                    if (avatarFile != null && avatarFile.Length > 0)
                    {
                        // Xóa ảnh cũ nếu tồn tại
                        if (!string.IsNullOrEmpty(vtuber.AvatarUrl))
                        {
                            var oldFileName = Path.GetFileName(vtuber.AvatarUrl);
                            if (!string.IsNullOrEmpty(oldFileName))
                            {
                                _fileService.DeleteFile(oldFileName, "vtubers");
                            }
                        }

                        // Upload ảnh mới
                        string? fileName = await _fileService.UploadImageAsync(avatarFile, "vtubers");
                        if (!string.IsNullOrEmpty(fileName))
                        {
                            vtuber.AvatarUrl = fileName;
                        }
                    }

                    if (coverImageFile != null && coverImageFile.Length > 0)
                    {
                        if (!string.IsNullOrEmpty(vtuber.CoverImageUrl))
                        {
                            var oldCoverName = Path.GetFileName(vtuber.CoverImageUrl);
                            if (!string.IsNullOrEmpty(oldCoverName)) _fileService.DeleteFile(oldCoverName, "vtubers");
                        }
                        string? coverFileName = await _fileService.UploadImageAsync(coverImageFile, "vtubers");
                        if (!string.IsNullOrEmpty(coverFileName)) vtuber.CoverImageUrl = coverFileName;
                    }

                    if (newSongVideoFile != null && newSongVideoFile.Length > 0)
                    {
                        if (!string.IsNullOrEmpty(vtuber.NewSongVideoUrl) && vtuber.NewSongVideoUrl.Contains("res.cloudinary.com"))
                        {
                            var oldVideoName = Path.GetFileName(vtuber.NewSongVideoUrl);
                            if (!string.IsNullOrEmpty(oldVideoName)) _fileService.DeleteFile(oldVideoName, "vtubers/songs");
                        }
                        vtuber.NewSongVideoUrl = await _fileService.UploadVideoAsync(newSongVideoFile, "vtubers/songs");
                    }
                    else if (!string.IsNullOrEmpty(model.NewSongVideoUrl))
                    {
                        vtuber.NewSongVideoUrl = model.NewSongVideoUrl;
                    }
                    else if (string.IsNullOrEmpty(model.NewSongVideoUrl) && newSongVideoFile == null)
                    {
                        // If user cleared the video link and didn't upload any file, remove the video url
                        if (!string.IsNullOrEmpty(vtuber.NewSongVideoUrl) && vtuber.NewSongVideoUrl.Contains("res.cloudinary.com"))
                        {
                            var oldVideoName = Path.GetFileName(vtuber.NewSongVideoUrl);
                            if (!string.IsNullOrEmpty(oldVideoName)) _fileService.DeleteFile(oldVideoName, "vtubers/songs");
                        }
                        vtuber.NewSongVideoUrl = null;
                    }

                    vtuber.Name = model.Name;
                    vtuber.Age = model.Age;
                    vtuber.DebutDate = model.DebutDate;
                    vtuber.Birthday = model.Birthday;
                    vtuber.Lore = model.Lore;
                    vtuber.AgencyId = model.AgencyId;
                    vtuber.IsIndependent = model.AgencyId == null;
                    vtuber.Region = model.Region;
                    vtuber.Language = model.Language;
                    vtuber.Tags = model.Tags;
                    vtuber.YoutubeUrl = model.YoutubeUrl;
                    vtuber.IntroVideoUrl = model.IntroVideoUrl;
                    vtuber.NewSongTitle = model.NewSongTitle;

                    _context.Update(vtuber);
                    await _context.SaveChangesAsync();

                    await _activityService.LogActivityAsync(vtuber.Name, vtuber.Lore, "Article", "Updated", User.Identity?.Name ?? "Admin", $"/Wiki/Details/{vtuber.Id}", "Updated VTuber");

                    TempData["SuccessMessage"] = $"VTuber '{vtuber.Name}' updated successfully!";
                    return RedirectToAction("Dashboard", "Admin");
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "Database error while updating VTuber {VtuberId}", id);
                    ModelState.AddModelError("", "Không thể cập nhật VTuber vào cơ sở dữ liệu. Kiểm tra Agency đã chọn và thử lại.");
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError("", $"Error updating VTuber: {ex.Message}");
                }
            }

            ViewBag.Agencies = await _context.Agencies.ToListAsync();
            ViewBag.CurrentAvatar = (await _context.Vtubers.FindAsync(id))?.AvatarUrl;
            ViewBag.Id = id;
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var vtuber = await _context.Vtubers
                .Include(v => v.Agency)
                .FirstOrDefaultAsync(v => v.Id == id);
                
            if (vtuber == null)
            {
                return NotFound();
            }

            // Tăng lượt xem
            try
            {
                vtuber.ViewCount++;
                _context.Update(vtuber);
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex, "Could not update view count for VTuber {VtuberId}", id);
            }
            
            return View(vtuber);
        }

        [HttpGet]
        public async Task<IActionResult> NewsDetails(int id)
        {
            var news = await _context.News.FindAsync(id);
            if (news == null) return NotFound();
            return View(news);
        }

        [HttpGet]
        public async Task<IActionResult> SearchSuggest(string query)
        {
            if (string.IsNullOrEmpty(query)) return Json(new List<object>());

            var vtubers = await _context.Vtubers
                .Include(v => v.Agency)
                .Where(v => EF.Functions.ILike(v.Name, $"%{query}%") ||
                    (v.Agency != null && EF.Functions.ILike(v.Agency.Name, $"%{query}%")))
                .OrderBy(v => v.Name)
                .Take(5)
                .Select(v => new {
                    id = v.Id,
                    name = v.Name,
                    avatarUrl = v.AvatarUrl,
                    subtext = v.Agency != null ? v.Agency.Name : "Independent",
                    type = "vtuber"
                })
                .ToListAsync();

            var agencies = await _context.Agencies
                .Where(a => EF.Functions.ILike(a.Name, $"%{query}%"))
                .OrderBy(a => a.Name)
                .Take(3)
                .Select(a => new {
                    id = a.Id,
                    name = a.Name,
                    avatarUrl = a.LogoUrl,
                    subtext = a.Focus ?? "Agency",
                    type = "agency"
                })
                .ToListAsync();

            var combined = vtubers.Cast<object>().Concat(agencies.Cast<object>()).ToList();

            return Json(combined);
        }
        [HttpGet]
        public async Task<IActionResult> AgencyDetails(int id)
        {
            var agency = await _context.Agencies
                .Include(a => a.Vtubers)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (agency == null)
            {
                return NotFound();
            }

            return View(agency);
        }
        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> ApiCreateAgency([FromBody] AgencyViewModel model)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    var agency = new Agency
                    {
                        Name = model.Name,
                        Region = model.Region,
                        Focus = model.Focus,
                        Description = model.Description ?? "Quickly added",
                        TalentCount = 0
                    };

                    _context.Agencies.Add(agency);
                    await _context.SaveChangesAsync();

                    return Json(new { success = true, id = agency.Id, name = agency.Name });
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(ex, "Database error while creating agency through API");
                    return StatusCode(500, new { success = false, message = "Không thể lưu agency vào cơ sở dữ liệu." });
                }
                catch (Exception ex)
                {
                    return Json(new { success = false, message = ex.Message });
                }
            }
            return Json(new { success = false, message = "Invalid data" });
        }
    }
}
