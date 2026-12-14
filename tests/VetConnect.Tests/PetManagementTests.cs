
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetConnect.Web.Data;
using VetConnect.Web.Models.Entities;
using VetConnect.Web.Models.Enums;
using VetConnect.Web.Security;
using VetConnect.Web.Services;
using VetConnect.Web.ViewModels.Pet;

namespace VetConnect.Tests;

public class PetManagementTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly ResourceOwnershipService _ownershipService;
    private readonly PetManagementService _service;
    private readonly ClaimsPrincipal _admin;

    // Her test için bağımsız veritabanı ve Identity altyapısı.
    public PetManagementTests()
    {
        _connection = new SqliteConnection(
            "Data Source=:memory:;Foreign Keys=True");

        _connection.Open();

        var services = new ServiceCollection();

        services.AddLogging();

        services.AddDbContext<ApplicationDbContext>(
            options => options.UseSqlite(_connection));

        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();

        _context = _scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        _userManager = _scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        _roleManager = _scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();

        _context.Database.Migrate();

        var seedService = new ClinicSeedService(_context);
        seedService.Seed();

        _ownershipService =
            new ResourceOwnershipService(_context);

        _service = new PetManagementService(
            _context,
            _ownershipService,
            _userManager);

        _admin = CreateActor(
            AppRoles.Admin, "test-admin");
    }

    // Test kullanıcısı ve rol bilgilerini oluştur.
    private ClaimsPrincipal CreateActor(
        string role, string userId)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, role)
        };

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, "Test"));
    }

    // Identity üzerinden gerçek test hesabı oluştur.
    private async Task<ApplicationUser> CreateUserAsync(
        string name,
        string email,
        string role,
        bool isActive = true)
    {
        if (!await _roleManager.RoleExistsAsync(role))
        {
            var roleResult = await _roleManager
                .CreateAsync(new IdentityRole(role));

            Assert.True(roleResult.Succeeded);
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = name,
            IsActive = isActive
        };

        var result = await _userManager.CreateAsync(user);

        Assert.True(result.Succeeded);

        result = await _userManager.AddToRoleAsync(
            user, role);

        Assert.True(result.Succeeded);

        return user;
    }

    // Geçerli hayvan ekleme modeli.
    private PetCreateViewModel CreateModel(
        string name = "Boncuk",
        string? ownerId = null,
        string? microchip = null)
    {
        return new PetCreateViewModel
        {
            OwnerId = ownerId,
            Name = name,
            Species = "Kedi",
            Breed = "British Shorthair",
            Gender = "Disi",
            WeightKg = 4.50m,
            MicrochipNumber = microchip
        };
    }

    // Test için hayvan kaydı oluştur.
    private async Task<Pet> CreatePetAsync(
        ApplicationUser owner,
        string name = "Boncuk",
        string? microchip = null)
    {
        var pet = new Pet
        {
            OwnerId = owner.Id,
            Name = name,
            Species = "Kedi",
            WeightKg = 4.50m,
            MicrochipNumber = microchip,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.Pets.Add(pet);
        await _context.SaveChangesAsync();

        return pet;
    }

    // Test için veteriner oluştur.
    private async Task<Veterinarian> CreateVeterinarianAsync()
    {
        var user = await CreateUserAsync(
            "Test Veteriner",
            "vet@test.local",
            AppRoles.Veterinarian);

        var clinic = await _context.Clinics.SingleAsync();

        var veterinarian = new Veterinarian
        {
            UserId = user.Id,
            ClinicId = clinic.Id,
            LicenseNumber = "VET-TEST-001",
            IsActive = true
        };

        _context.Veterinarians.Add(veterinarian);
        await _context.SaveChangesAsync();

        return veterinarian;
    }

    // Test için gelecekteki bir randevu oluştur.
    private async Task<Appointment> CreateAppointmentAsync(
        Pet pet,
        Veterinarian veterinarian)
    {
        var service = new Service
        {
            ClinicId = veterinarian.ClinicId,
            Name = "Genel Muayene",
            DurationMinutes = 30,
            Price = 500m,
            IsActive = true
        };

        _context.Services.Add(service);
        await _context.SaveChangesAsync();

        _context.VeterinarianServices.Add(
            new VeterinarianService
            {
                VeterinarianId = veterinarian.Id,
                ServiceId = service.Id
            });

        var start = DateTime.UtcNow.AddDays(7);

        var appointment = new Appointment
        {
            PetId = pet.Id,
            VeterinarianId = veterinarian.Id,
            ServiceId = service.Id,
            StartTimeUtc = start,
            EndTimeUtc = start.AddMinutes(30),
            ServiceDurationMinutesSnapshot = 30,
            ServicePriceSnapshot = 500m,
            Status = AppointmentStatus.Pending
        };

        _context.Appointments.Add(appointment);
        await _context.SaveChangesAsync();

        return appointment;
    }

    // TEST 1:
    // Member yalnızca kendi adına hayvan oluşturabilir.
    [Fact]
    public async Task CreatePet_MemberCanOnlyCreateForSelf()
    {
        var member = await CreateUserAsync(
            "Birinci Uye",
            "member1@test.local",
            AppRoles.Member);

        var otherMember = await CreateUserAsync(
            "Ikinci Uye",
            "member2@test.local",
            AppRoles.Member);

        var actor = CreateActor(
            AppRoles.Member, member.Id);

        // Bilerek başka kullanıcının ID'sini gönder.
        var model = CreateModel(
            ownerId: otherMember.Id);

        var result = await _service.CreatePetAsync(
            actor, model);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var saved = await _context.Pets.SingleAsync();

        Assert.Equal(member.Id, saved.OwnerId);
        Assert.NotEqual(otherMember.Id, saved.OwnerId);
        Assert.Equal("Boncuk", saved.Name);
        Assert.True(saved.IsActive);
    }

    // TEST 2:
    // Admin yalnızca aktif Member adına hayvan oluşturabilir.
    [Fact]
    public async Task CreatePet_AdminRequiresActiveMemberOwner()
    {
        var activeMember = await CreateUserAsync(
            "Aktif Uye",
            "active@test.local",
            AppRoles.Member);

        var inactiveMember = await CreateUserAsync(
            "Pasif Uye",
            "inactive@test.local",
            AppRoles.Member,
            false);

        var veterinarian = await CreateUserAsync(
            "Veteriner",
            "vet@test.local",
            AppRoles.Veterinarian);

        // Sahibi seçilmemiş, pasif veya uygunsuz hesaplar.
        string?[] invalidOwners =
        {
            null,
            inactiveMember.Id,
            veterinarian.Id,
            "gecersiz-kullanici"
        };

        foreach (var ownerId in invalidOwners)
        {
            var invalidModel = CreateModel(
                ownerId: ownerId);

            var invalidResult =
                await _service.CreatePetAsync(
                    _admin, invalidModel);

            Assert.False(invalidResult.Succeeded);

            Assert.Equal(
                ServiceStatusCode.ValidationError,
                invalidResult.StatusCode);
        }

        Assert.Empty(_context.Pets);

        var page = await _service.GetCreateModelAsync(
            _admin);

        Assert.NotNull(page);
        Assert.True(page.IsAdmin);

        var option = Assert.Single(page.Owners);

        Assert.Equal(activeMember.Id, option.Value);

        var model = CreateModel(
            ownerId: activeMember.Id);

        var result = await _service.CreatePetAsync(
            _admin, model);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var saved = await _context.Pets.SingleAsync();

        Assert.Equal(activeMember.Id, saved.OwnerId);
    }

    // TEST 3:
    // Member başka üyeye ait hayvanı yönetemez.
    [Fact]
    public async Task Pet_MemberCannotAccessOtherOwnersPets()
    {
        var first = await CreateUserAsync(
            "Birinci Uye",
            "first@test.local",
            AppRoles.Member);

        var second = await CreateUserAsync(
            "Ikinci Uye",
            "second@test.local",
            AppRoles.Member);

        var ownPet = await CreatePetAsync(
            first, "Boncuk");

        var otherPet = await CreatePetAsync(
            second, "Pamuk");

        var actor = CreateActor(
            AppRoles.Member, first.Id);

        var pets = await _service.GetPetsAsync(actor);

        var visible = Assert.Single(pets);

        Assert.Equal(ownPet.Id, visible.Id);
        Assert.True(visible.CanManage);

        Assert.Null(await _service.GetPetByIdAsync(
            actor, otherPet.Id));

        Assert.Null(await _service.GetEditModelAsync(
            actor, otherPet.Id));

        var updateResult = await _service.UpdatePetAsync(
            actor,
            otherPet.Id,
            CreateModel("Degistirilen Hayvan"));

        var deactivateResult =
            await _service.DeactivatePetAsync(
                actor, otherPet.Id);

        Assert.False(updateResult.Succeeded);
        Assert.False(deactivateResult.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Forbidden,
            updateResult.StatusCode);

        Assert.Equal(
            ServiceStatusCode.Forbidden,
            deactivateResult.StatusCode);

        _context.ChangeTracker.Clear();

        var saved = await _context.Pets
            .SingleAsync(p => p.Id == otherPet.Id);

        Assert.Equal("Pamuk", saved.Name);
        Assert.True(saved.IsActive);
    }

    // TEST 4:
    // Veteriner ilişkili hastaları yalnızca okuyabilir.
    [Fact]
    public async Task Pet_VeterinarianHasReadOnlyPatientAccess()
    {
        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var relatedPet = await CreatePetAsync(
            member, "Boncuk");

        var unrelatedPet = await CreatePetAsync(
            member, "Pamuk");

        var veterinarian =
            await CreateVeterinarianAsync();

        await CreateAppointmentAsync(
            relatedPet, veterinarian);

        var actor = CreateActor(
            AppRoles.Veterinarian,
            veterinarian.UserId);

        var pets = await _service.GetPetsAsync(actor);

        var visible = Assert.Single(pets);

        Assert.Equal(relatedPet.Id, visible.Id);
        Assert.False(visible.CanManage);

        var details = await _service.GetPetByIdAsync(
            actor, relatedPet.Id);

        Assert.NotNull(details);
        Assert.False(details.CanManage);

        Assert.Null(await _service.GetPetByIdAsync(
            actor, unrelatedPet.Id));

        Assert.Null(await _service.GetEditModelAsync(
            actor, relatedPet.Id));

        Assert.Null(await _service.GetCreateModelAsync(
            actor));

        var createResult = await _service.CreatePetAsync(
            actor, CreateModel());

        var updateResult = await _service.UpdatePetAsync(
            actor, relatedPet.Id, CreateModel());

        var deactivateResult =
            await _service.DeactivatePetAsync(
                actor, relatedPet.Id);

        foreach (var result in new[]
        {
            createResult,
            updateResult,
            deactivateResult
        })
        {
            Assert.False(result.Succeeded);

            Assert.Equal(
                ServiceStatusCode.Forbidden,
                result.StatusCode);
        }

        _context.ChangeTracker.Clear();

        Assert.Equal(2, await _context.Pets.CountAsync());
    }

    // TEST 5:
    // Hayvan bilgileri düzenlenir, sahiplik korunur.
    [Fact]
    public async Task UpdatePet_PreservesOwnerAndCreationDate()
    {
        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var otherMember = await CreateUserAsync(
            "Diger Uye",
            "other@test.local",
            AppRoles.Member);

        var pet = await CreatePetAsync(member);

        var originalCreatedAt = pet.CreatedAtUtc;

        var actor = CreateActor(
            AppRoles.Member, member.Id);

        var model = new PetCreateViewModel
        {
            OwnerId = otherMember.Id,
            Name = "Yeni Boncuk",
            Species = "Kedi",
            Breed = "Tekir",
            Gender = "Erkek",
            WeightKg = 5.25m,
            Notes = "Guncellenen not"
        };

        var result = await _service.UpdatePetAsync(
            actor, pet.Id, model);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var saved = await _context.Pets
            .SingleAsync(p => p.Id == pet.Id);

        Assert.Equal("Yeni Boncuk", saved.Name);
        Assert.Equal("Tekir", saved.Breed);
        Assert.Equal(5.25m, saved.WeightKg);
        Assert.Equal("Guncellenen not", saved.Notes);

        Assert.Equal(member.Id, saved.OwnerId);
        Assert.Equal(originalCreatedAt, saved.CreatedAtUtc);
        Assert.True(saved.IsActive);
    }

    // TEST 6:
    // Mikroçip numarası benzersiz olmalıdır.
    [Fact]
    public async Task Pet_RejectsDuplicateMicrochipNumber()
    {
        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var actor = CreateActor(
            AppRoles.Member, member.Id);

        var first = await CreatePetAsync(
            member, "Boncuk", "900123456789001");

        var second = await CreatePetAsync(
            member, "Pamuk", "900123456789002");

        var model = CreateModel(
            "Yeni Hayvan",
            microchip: first.MicrochipNumber);

        var result = await _service.CreatePetAsync(
            actor, model);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        // Başka hayvanın mikroçip numarası kullanılamaz.
        result = await _service.UpdatePetAsync(
            actor, second.Id, model);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        // Hayvan kendi mikroçip numarasını koruyabilir.
        result = await _service.UpdatePetAsync(
            actor, first.Id, model);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        Assert.Equal(2, await _context.Pets.CountAsync());

        var saved = await _context.Pets
            .SingleAsync(p => p.Id == second.Id);

        Assert.Equal(
            "900123456789002",
            saved.MicrochipNumber);
    }

    // TEST 7:
    // Geçersiz veriler ve Türkçe bölgesel ayarlar.
    [Fact]
    public async Task CreatePet_ValidatesFormAndDecimalCulture()
    {
        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var actor = CreateActor(
            AppRoles.Member, member.Id);

        var originalCulture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture =
                CultureInfo.GetCultureInfo("tr-TR");

            var invalidModels = new[]
            {
                new PetCreateViewModel
                {
                    Name = "",
                    Species = "Kedi"
                },
                new PetCreateViewModel
                {
                    Name = "Boncuk",
                    Species = ""
                },
                new PetCreateViewModel
                {
                    Name = "Boncuk",
                    Species = "Kedi",
                    BirthDate = DateOnly.FromDateTime(
                        DateTime.UtcNow.AddDays(2))
                },
                new PetCreateViewModel
                {
                    Name = "Boncuk",
                    Species = "Kedi",
                    WeightKg = 0m
                },
                new PetCreateViewModel
                {
                    Name = "Boncuk",
                    Species = "Kedi",
                    WeightKg = 501m
                },
                new PetCreateViewModel
                {
                    Name = "Boncuk",
                    Species = "Kedi",
                    WeightKg = 4.567m
                }
            };

            foreach (var model in invalidModels)
            {
                var result =
                    await _service.CreatePetAsync(
                        actor, model);

                Assert.False(result.Succeeded);

                Assert.Equal(
                    ServiceStatusCode.ValidationError,
                    result.StatusCode);
            }

            Assert.Empty(_context.Pets);

            // Türkçe bölgesel ayarlarda geçerli decimal değer.
            var validModel = CreateModel();

            validModel.WeightKg = 0.05m;

            var validResult =
                await _service.CreatePetAsync(
                    actor, validModel);

            Assert.True(validResult.Succeeded);

            _context.ChangeTracker.Clear();

            var saved = await _context.Pets.SingleAsync();

            Assert.Equal(0.05m, saved.WeightKg);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    // TEST 8:
    // Aktif randevusu olan hayvan pasifleştirilemez.
    [Fact]
    public async Task DeactivatePet_ProtectsActiveAppointments()
    {
        var member = await CreateUserAsync(
            "Test Uye",
            "member@test.local",
            AppRoles.Member);

        var pet = await CreatePetAsync(member);

        var veterinarian =
            await CreateVeterinarianAsync();

        var appointment = await CreateAppointmentAsync(
            pet, veterinarian);

        var actor = CreateActor(
            AppRoles.Member, member.Id);

        // Bekleyen randevu korunmalı.
        var result = await _service.DeactivatePetAsync(
            actor, pet.Id);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        // Onaylanmış randevu da korunmalı.
        appointment.Status = AppointmentStatus.Approved;

        await _context.SaveChangesAsync();

        result = await _service.DeactivatePetAsync(
            actor, pet.Id);

        Assert.False(result.Succeeded);

        Assert.Equal(
            ServiceStatusCode.Conflict,
            result.StatusCode);

        Assert.True(await _context.Pets.AnyAsync(
            p => p.Id == pet.Id && p.IsActive));

        // Randevu iptal edilince pasifleştirme yapılabilmeli.
        appointment.Status = AppointmentStatus.Cancelled;
        appointment.CancellationReason = "Test iptali";

        await _context.SaveChangesAsync();

        result = await _service.DeactivatePetAsync(
            actor, pet.Id);

        Assert.True(result.Succeeded);

        _context.ChangeTracker.Clear();

        var savedPet = await _context.Pets
            .SingleAsync(p => p.Id == pet.Id);

        Assert.False(savedPet.IsActive);

        // Geçmiş randevu kaydı silinmemeli.
        Assert.True(await _context.Appointments.AnyAsync(
            a => a.Id == appointment.Id));

        // Pasif hayvan için yeni randevu yetkisi olmamalı.
        Assert.False(await _ownershipService
            .CanBookAppointmentForPetAsync(
                actor, pet.Id));

        // Hayvan sahibi geçmiş bilgileri görebilmeli.
        var details = await _service.GetPetByIdAsync(
            actor, pet.Id);

        Assert.NotNull(details);
        Assert.False(details.IsActive);
    }

    // Test bitiminde geçici kaynakları kapat.
    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
        _connection.Dispose();
    }
}
