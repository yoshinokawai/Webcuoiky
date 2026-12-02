using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using WebWikiForum.Models;

namespace WebWikiForum.Services
{
    public class FileService : IFileService
    {
        private readonly Cloudinary? _cloudinary;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<FileService> _logger;
        private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif"
        };
        private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".webm"
        };

        public FileService(
            IOptions<CloudinarySettings> config,
            IWebHostEnvironment environment,
            ILogger<FileService> logger)
        {
            _environment = environment;
            _logger = logger;

            var settings = config.Value;
            if (!string.IsNullOrWhiteSpace(settings.CloudName) &&
                !string.IsNullOrWhiteSpace(settings.ApiKey) &&
                !string.IsNullOrWhiteSpace(settings.ApiSecret))
            {
                _cloudinary = new Cloudinary(new Account(
                    settings.CloudName,
                    settings.ApiKey,
                    settings.ApiSecret));
            }
            else if (_environment.IsDevelopment())
            {
                _logger.LogWarning("Cloudinary is not configured; uploads will be stored in wwwroot/uploads for development.");
            }
        }

        public async Task<string?> UploadImageAsync(IFormFile file, string folderName)
        {
            if (file == null || file.Length == 0)
                return null;

            if (_cloudinary == null)
                return await SaveLocallyAsync(file, folderName, ImageExtensions);

            var uploadResult = new ImageUploadResult();

            using (var stream = file.OpenReadStream())
            {
                var uploadParams = new ImageUploadParams()
                {
                    File = new FileDescription(file.FileName, stream),
                    Folder = "vtwiki/" + folderName,
                    // Tùy chọn: Biến đổi để giữ kích thước nhất quán
                    Transformation = new Transformation().Quality(100).Effect("improve").Effect("sharpen:100").FetchFormat("auto").Dpr("auto")
                };

                uploadResult = await _cloudinary.UploadAsync(uploadParams);
            }

            if (uploadResult.Error != null)
            {
                throw new Exception($"Cloudinary Upload Error: {uploadResult.Error.Message}");
            }

            // Trả về URL bảo mật đầy đủ
            return uploadResult.SecureUrl?.ToString();
        }

        public async Task<string?> UploadVideoAsync(IFormFile file, string folderName)
        {
            if (file == null || file.Length == 0)
                return null;

            if (_cloudinary == null)
                return await SaveLocallyAsync(file, folderName, VideoExtensions);

            var uploadResult = new VideoUploadResult();

            using (var stream = file.OpenReadStream())
            {
                var uploadParams = new VideoUploadParams()
                {
                    File = new FileDescription(file.FileName, stream),
                    Folder = "vtwiki/" + folderName
                };

                uploadResult = await _cloudinary.UploadAsync(uploadParams);
            }

            if (uploadResult.Error != null)
            {
                throw new Exception($"Cloudinary Video Upload Error: {uploadResult.Error.Message}");
            }

            return uploadResult.SecureUrl?.ToString();
        }

        private async Task<string> SaveLocallyAsync(
            IFormFile file,
            string folderName,
            HashSet<string> allowedExtensions)
        {
            if (!_environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "Cloudinary is not configured. Configure Cloudinary:CloudName, Cloudinary:ApiKey, and Cloudinary:ApiSecret before uploading files.");
            }

            var extension = Path.GetExtension(Path.GetFileName(file.FileName));
            if (!allowedExtensions.Contains(extension))
            {
                throw new InvalidOperationException($"Files with the '{extension}' extension are not supported.");
            }

            var folderSegments = folderName.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (folderSegments.Length == 0 ||
                Array.Exists(folderSegments, segment => segment == "." || segment == ".." ||
                    segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            {
                throw new InvalidOperationException("The upload folder is invalid.");
            }

            var webRoot = _environment.WebRootPath ??
                Path.Combine(_environment.ContentRootPath, "wwwroot");
            var relativeFolder = Path.Combine(new[] { webRoot, "uploads", "vtwiki" }
                .Concat(folderSegments)
                .ToArray());
            Directory.CreateDirectory(relativeFolder);

            var fileName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
            var filePath = Path.Combine(relativeFolder, fileName);
            await using (var stream = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write))
            {
                await file.CopyToAsync(stream);
            }

            var folderUrl = string.Join("/", folderSegments);
            return $"/uploads/vtwiki/{folderUrl}/{fileName}";
        }

        public void DeleteFile(string fileName, string folderName)
        {
            // Lưu ý: Xóa file trên Cloudinary yêu cầu PublicId, không phải filename/URL.
            // Với cách triển khai đơn giản, có thể bỏ qua hoặc phân tích public ID từ URL.
            // Vì đây là demo, bỏ qua việc xóa cho đơn giản.
            if (string.IsNullOrEmpty(fileName)) return;
        }
    }
}
