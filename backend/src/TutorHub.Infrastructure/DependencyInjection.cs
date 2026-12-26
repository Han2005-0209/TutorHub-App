using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TutorHub.Application.Common;
using TutorHub.Application.Services;
using TutorHub.Infrastructure.Payments;
using TutorHub.Infrastructure.Persistence;
using TutorHub.Infrastructure.Services;
using TutorHub.Infrastructure.Storage;

namespace TutorHub.Infrastructure;

/// <summary>Đăng ký CSDL, dịch vụ nghiệp vụ và tác vụ nền vào bộ chứa phụ thuộc.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");

        var tyLePhi = decimal.TryParse(
            configuration["BookingPolicy:DefaultPlatformFeePercent"],
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out var parsedFee)
            ? parsedFee
            : 12m;

        var gioTuGiaiNgan = int.TryParse(
            configuration["BookingPolicy:AutoDisbursementHours"],
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var parsedHours) && parsedHours > 0
            ? parsedHours
            : 24;

        services.AddSingleton(new BookingPolicyOptions
        {
            DefaultPlatformFeePercent = tyLePhi,
            AutoDisbursementHours = gioTuGiaiNgan
        });

        services.AddMemoryCache();

        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContextPool<AppDbContext>(options =>
            {
                options.UseSqlServer(connectionString, sqlOptions =>
                {
                    sqlOptions.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                });
            }, poolSize: 128);
        }
        else
        {
            services.AddDbContext<AppDbContext>(_ => { });
        }

        services.AddSingleton<IKiemDuyetNoiDungService, KiemDuyetNoiDungService>();
        services.AddSingleton<IGuiEmailService, GuiEmailService>();
        services.AddScoped<IKiemTraSucKhoeService, KiemTraSucKhoeService>();
        services.AddScoped<IXacThucService, XacThucService>();
        services.AddScoped<IGiaSuVaMonHocService, GiaSuVaMonHocService>();
        services.AddScoped<IBangDieuKhienService, BangDieuKhienService>();
        services.AddScoped<IDonDatLichService, DonDatLichService>();
        services.AddScoped<IDanhGiaService, DanhGiaService>();
        services.AddScoped<IViVaTaiChinhService, ViVaTaiChinhService>();
        services.AddScoped<IHoiThoaiService, HoiThoaiService>();
        services.AddScoped<IVanHanhService, VanHanhService>();
        services.AddScoped<ITroLyService, TroLyService>();
        services.AddScoped<ILuuTruTepService, LuuTruTepService>();
        services.AddScoped<IPayOsClient, PayOsClient>();
        services.AddHostedService<TuDongXuLyDonVaGiaiNganBackgroundService>();

        return services;
    }
}
