using Aqua.Models;

namespace Aqua.Services
{
    // FR-05: saves uploaded files and validates them
    public class FileStorage
    {
        public const long MaxFileSize = 10 * 1024 * 1024;     // 10 MB per supporting document
        public const long MaxZipSize = 50 * 1024 * 1024;      // 50 MB ZIP package
        public const long MaxImageSize = 3 * 1024 * 1024;     // 3 MB branding image
        public static readonly string[] AllowedExtensions = { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".jpg", ".jpeg", ".png" };
        public static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        private readonly string _folder;
        private readonly string _brandingFolder;

        public FileStorage(IWebHostEnvironment env)
        {
            _folder = Path.Combine(env.ContentRootPath, "Controllers", "Data", "uploads");
            _brandingFolder = Path.Combine(env.WebRootPath, "uploads", "branding");
            Directory.CreateDirectory(_folder);
            Directory.CreateDirectory(_brandingFolder);
        }

        public static string AcceptAttribute => string.Join(",", AllowedExtensions);

        // Returns an error message, or null when the file is valid
        public string? Validate(IFormFile file, DocumentKind kind)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (file.Length == 0)
                return $"'{file.FileName}' is empty.";

            if (kind == DocumentKind.Zip)
            {
                if (ext != ".zip") return $"'{file.FileName}' must be a .zip file.";
                if (file.Length > MaxZipSize) return $"'{file.FileName}' is larger than 50 MB.";
                return null;
            }

            if (file.Length > MaxFileSize)
                return $"'{file.FileName}' is larger than 10 MB.";
            if (!AllowedExtensions.Contains(ext))
                return $"'{file.FileName}' is not allowed. Allowed: PDF, Word, Excel, JPG, PNG.";
            return null;
        }

        public async Task<ProjectDocument> SaveAsync(IFormFile file, DocumentKind kind, int uploadedById)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            var storedName = $"{Guid.NewGuid():N}{ext}";

            using (var stream = new FileStream(Path.Combine(_folder, storedName), FileMode.Create))
                await file.CopyToAsync(stream);

            var name = Path.GetFileName(file.FileName);
            return new ProjectDocument
            {
                Kind = kind,
                FileName = name.Length > 255 ? name[..255] : name,
                StoredFileName = storedName,
                ContentType = string.IsNullOrEmpty(file.ContentType) ? "application/octet-stream" : file.ContentType,
                FileSize = file.Length,
                UploadedById = uploadedById,
                UploadedAt = DateTime.Now
            };
        }

        public string GetPath(string storedFileName) => Path.Combine(_folder, storedFileName);

        public void Delete(string storedFileName)
        {
            var path = GetPath(storedFileName);
            if (File.Exists(path)) File.Delete(path);
        }

        // ----- Branding images (public, served from wwwroot/uploads/branding) -----
        public string? ValidateImage(IFormFile file)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!ImageExtensions.Contains(ext)) return "Use a JPG, PNG or WEBP image.";
            if (file.Length > MaxImageSize) return "The image is larger than 3 MB.";
            return null;
        }

        public async Task<string> SaveBrandingAsync(IFormFile file, string slot)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            var name = $"{slot}-{DateTime.Now:yyyyMMddHHmmss}{ext}";
            using (var stream = new FileStream(Path.Combine(_brandingFolder, name), FileMode.Create))
                await file.CopyToAsync(stream);
            return "/uploads/branding/" + name;
        }

        public void DeleteBranding(string? url)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith("/uploads/branding/")) return;
            var path = Path.Combine(_brandingFolder, Path.GetFileName(url));
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

