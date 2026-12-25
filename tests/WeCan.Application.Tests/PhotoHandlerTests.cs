using WeCan.Application.Features.Communities.RemoveCommunityCover;
using WeCan.Application.Features.Communities.SetCommunityCover;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.RemoveEventCover;
using WeCan.Application.Features.Events.SetEventCover;
using WeCan.Application.Features.Media.AddProfilePhoto;
using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Media.Uploads;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Media;
using Xunit;

namespace WeCan.Application.Tests;

/// <summary>The order of the checks of an upload, and that no file is left behind.</summary>
public sealed class PhotoHandlerTests
{
    private static readonly CallerIdentity Person = new CallerIdentity.Account(Guid.NewGuid(), Guid.NewGuid());

    // Every port writes down when it was asked.
    private readonly List<string> steps = [];
    private readonly Photos photos;
    private readonly Storage storage;
    private readonly Limits limits;
    private readonly Processor processor;

    public PhotoHandlerTests()
    {
        photos = new Photos(steps);
        storage = new Storage(steps);
        limits = new Limits(steps);
        processor = new Processor(steps);
    }

    [Fact]
    public async Task TheKeyIsNotedBeforeTheFilesAreStoredAsync()
    {
        Assert.IsType<ProfilePhotosResult.Listed>(await AddAsync());
        Assert.Equal(["can add", "limit", "process", "reserve", "save", "add", "list"], steps);
        Assert.Matches("^[0-9a-f]{32}$", storage.Key!);
        Assert.Equal(storage.Key, photos.Reserved);
        Assert.Equal(storage.Key, photos.Added);
    }

    [Fact]
    public async Task NothingIsWorkedOnThatWouldBeRefusedAnywayAsync()
    {
        Assert.IsType<ProfilePhotosResult.Forbidden>(await AddAsync(new CallerIdentity.External("https://id.test", "a")));
        storage.IsAvailable = false;
        Assert.IsType<ProfilePhotosResult.StorageUnavailable>(await AddAsync());
        Assert.Empty(steps);

        storage.IsAvailable = true;
        photos.Early = new PhotoChange.Full();
        Assert.IsType<ProfilePhotosResult.Full>(await AddAsync());
        Assert.Equal(["can add"], steps);

        steps.Clear();
        photos.Early = new PhotoChange.Done();
        limits.RetryAfter = TimeSpan.FromHours(3);
        Assert.Equal(new ProfilePhotosResult.LimitReached(TimeSpan.FromHours(3)), await AddAsync());
        Assert.Equal(["can add", "limit"], steps);
    }

    [Fact]
    public async Task ABadPictureIsNeverStoredAsync()
    {
        foreach (var (outcome, expected) in new (PhotoProcessing, ProfilePhotosResult)[]
        {
            (new PhotoProcessing.NotReadable(), new ProfilePhotosResult.NotReadable()),
            (new PhotoProcessing.TooSmall(), new ProfilePhotosResult.TooSmall()),
            (new PhotoProcessing.TooLarge(), new ProfilePhotosResult.TooLarge())
        })
        {
            processor.Outcome = outcome;
            Assert.Equal(expected, await AddAsync());
        }

        Assert.DoesNotContain("reserve", steps);
        Assert.Null(storage.Key);
    }

    [Fact]
    public async Task AFailureAfterTheNoteLeavesItForTheCleanupAsync()
    {
        storage.Works = false;
        Assert.IsType<ProfilePhotosResult.StorageUnavailable>(await AddAsync());
        Assert.NotNull(photos.Reserved);
        Assert.Null(photos.Added);

        // The last place was taken while the picture was worked on.
        storage.Works = true;
        photos.Late = new PhotoChange.Full();
        Assert.IsType<ProfilePhotosResult.Full>(await AddAsync());
        Assert.Equal(storage.Key, photos.Reserved);
    }

    [Fact]
    public async Task ACoverIsCheckedAndStoredInTheSameOrderAsync()
    {
        var covers = new Covers(steps);
        var change = new CoverChange(covers, Upload(), TimeProvider.System);
        var subject = new CoverSubject(PhotoPurpose.EventCover, Guid.NewGuid());
        Task<CoverResult> SetAsync() => change.AddAsync(Guid.NewGuid(), subject, new File(), CancellationToken.None);

        Assert.IsType<CoverResult.Added>(await SetAsync());
        Assert.Equal(["may change", "limit", "process", "reserve", "save", "add cover"], steps);
        Assert.Equal(storage.Key, covers.Added);

        steps.Clear();
        processor.Outcome = new PhotoProcessing.TooSmall();
        Assert.Equal(new CoverResult.NotStored(new PhotoUploadResult.TooSmall()), await SetAsync());
        Assert.Equal(["may change", "limit", "process"], steps);

        steps.Clear();
        covers.Refusal = new Refusal.RoleRequired();
        Assert.Equal(new CoverResult.Refused(new Refusal.RoleRequired()), await SetAsync());
        Assert.Equal(["may change"], steps);

        steps.Clear();
        storage.IsAvailable = false;
        Assert.Equal(new CoverResult.NotStored(new PhotoUploadResult.Unavailable()), await SetAsync());
        Assert.Empty(steps);
    }

    [Theory]
    [InlineData(false, false, "NotFound")]
    [InlineData(true, true, "Forbidden")]
    [InlineData(true, false, null)]
    public async Task EveryCoverOperationAsksTheGateFirstAsync(bool open, bool outsider, string? expected)
    {
        var covers = new Covers(steps);
        var change = new CoverChange(covers, Upload(), TimeProvider.System);
        var gate = new FeatureGate(new Caller(outsider ? new CallerIdentity.External("https://id.test", "a") : Person),
            new Switches(open));
        var id = Guid.NewGuid();
        Refusal?[] refusals =
        [
            (await new SetEventCoverHandler(gate, change).HandleAsync(id, new File(), default)
                as CoverResult.Refused)?.Reason,
            (await new SetCommunityCoverHandler(gate, change).HandleAsync(id, new File(), default)
                as CoverResult.Refused)?.Reason,
            await new RemoveEventCoverHandler(gate, covers, TimeProvider.System).HandleAsync(id, default),
            await new RemoveCommunityCoverHandler(gate, covers, TimeProvider.System).HandleAsync(id, default)
        ];
        Assert.All(refusals, refusal => Assert.Equal(expected, refusal?.GetType().Name));
        Assert.Equal(expected is null
            ? [PhotoPurpose.EventCover, PhotoPurpose.CommunityCover, PhotoPurpose.EventCover, PhotoPurpose.CommunityCover]
            : [], covers.Changed);
    }

    [Fact]
    public async Task FilesStayNotedUntilTheStorageDeletedThemAsync()
    {
        var cleanup = new PhotoCleanup(photos, storage, TimeProvider.System);
        photos.Due = ["one", "two"];
        storage.Works = false;
        Assert.Equal(0, await cleanup.RunAsync(CancellationToken.None));
        Assert.Equal(["one", "two"], photos.Due);
        storage.IsAvailable = false;
        Assert.Equal(0, await cleanup.RunAsync(CancellationToken.None));
        (storage.IsAvailable, storage.Works) = (true, true);
        Assert.Equal(2, await cleanup.RunAsync(CancellationToken.None));
        Assert.Empty(photos.Due);
    }

    private Task<ProfilePhotosResult> AddAsync(CallerIdentity? caller = null) =>
        new AddProfilePhotoHandler(new Caller(caller ?? Person), photos,
            Upload(),
            new ProfilePhotoReader(photos, storage), TimeProvider.System)
            .HandleAsync(new File(), replaces: null, CancellationToken.None);

    private PhotoUpload Upload() => new(photos, processor, storage, limits, TimeProvider.System);

    private sealed class Covers(List<string> steps) : ICovers
    {
        public Refusal? Refusal { get; set; }

        public string? Added { get; private set; }

        public List<PhotoPurpose> Changed { get; } = [];

        public Task<Refusal?> CanChangeAsync(Guid userId, CoverSubject subject, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            steps.Add("may change");
            return Task.FromResult(Refusal);
        }

        public Task<Refusal?> AddAsync(Guid userId, CoverSubject subject, string storageKey, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            steps.Add("add cover");
            Changed.Add(subject.Purpose);
            Added = storageKey;
            return Task.FromResult<Refusal?>(null);
        }

        public Task<Refusal?> RemoveAsync(Guid userId, CoverSubject subject, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Changed.Add(subject.Purpose);
            return Task.FromResult<Refusal?>(null);
        }
    }

    private sealed class Switches(bool open) : IFeatureSwitches
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(
                open ? new HashSet<DiscoveryFeature> { DiscoveryFeature.Events, DiscoveryFeature.Communities } : []);
    }

    private sealed class File : IUploadedFile
    {
        public Task<ReadOnlyMemory<byte>?> ReadAsync(int mostBytes, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Only the image library reads the file.");
    }

    private sealed class Caller(CallerIdentity identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Processor(List<string> steps) : IPhotoProcessor
    {
        public PhotoProcessing Outcome { get; set; } =
            new PhotoProcessing.Ready(new ProcessedPhoto(new byte[] { 1 }, new byte[] { 2 }));

        public Task<PhotoProcessing> ProcessAsync(IUploadedFile file, CancellationToken cancellationToken)
        {
            steps.Add("process");
            return Task.FromResult(Outcome);
        }
    }

    private sealed class Limits(List<string> steps) : ISharedRateLimits
    {
        public TimeSpan? RetryAfter { get; set; }

        public Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken)
        {
            steps.Add("limit");
            return Task.FromResult(RetryAfter);
        }

        public Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class Storage(List<string> steps) : IPhotoStorage
    {
        public string? Key { get; private set; }

        public bool IsAvailable { get; set; } = true;

        public bool Works { get; set; } = true;

        public Task<bool> SaveAsync(string storageKey, ProcessedPhoto photo, CancellationToken cancellationToken)
        {
            steps.Add("save");
            Key = storageKey;
            return Task.FromResult(Works);
        }

        public Task<bool> DeleteAsync(string storageKey, CancellationToken cancellationToken) =>
            Task.FromResult(Works);

        public PhotoLinks Links(string storageKey) => throw new InvalidOperationException("No photo is listed.");
    }

    private sealed class Photos(List<string> steps) : IProfilePhotos
    {
        public PhotoChange Early { get; set; } = new PhotoChange.Done();

        public PhotoChange Late { get; set; } = new PhotoChange.Done();

        public string? Reserved { get; private set; }

        public string? Added { get; private set; }

        public List<string> Due { get; set; } = [];

        public Task<IReadOnlyList<ProfilePhoto>?> ListAsync(Guid userId, CancellationToken cancellationToken)
        {
            steps.Add("list");
            return Task.FromResult<IReadOnlyList<ProfilePhoto>?>([]);
        }

        public Task<PhotoChange> CanAddAsync(Guid userId, Guid? replaces, CancellationToken cancellationToken)
        {
            steps.Add("can add");
            return Task.FromResult(Early);
        }

        public Task ReserveAsync(string storageKey, DateTimeOffset until, CancellationToken cancellationToken)
        {
            steps.Add("reserve");
            Reserved = storageKey;
            return Task.CompletedTask;
        }

        public Task<PhotoChange> AddAsync(Guid userId, string storageKey, Guid? replaces, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            steps.Add("add");
            Added = Late is PhotoChange.Done ? storageKey : null;
            return Task.FromResult(Late);
        }

        public Task<PhotoChange> OrderAsync(Guid userId, IReadOnlyList<Guid> photoIds,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PhotoChange> RemoveAsync(Guid userId, Guid photoId, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> ForgetAsync(DateTimeOffset refusedBefore, CancellationToken cancellationToken) =>
            Task.FromResult(0);

        public Task<IReadOnlyList<string>> DueForDeletionAsync(DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([.. Due]);

        public Task DeletedAsync(string storageKey, CancellationToken cancellationToken)
        {
            Due.Remove(storageKey);
            return Task.CompletedTask;
        }
    }
}
