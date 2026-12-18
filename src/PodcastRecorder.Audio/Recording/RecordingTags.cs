namespace PodcastRecorder.Audio.Recording;

/// <summary>
/// File information (artist, title and the like) written into a finished recording. Null or
/// empty fields are left out.
/// </summary>
public sealed record RecordingTags(
    string? Title = null,
    string? Artist = null,
    string? Album = null,
    uint? Track = null,
    uint? Year = null,
    string? Genre = null,
    string? Comment = null,
    string? CoverImagePath = null);

/// <summary>
/// Writes <see cref="RecordingTags"/> with TagLib#: ID3v2.3 in MP3 (the version Windows Explorer and
/// most players read), Vorbis comments in FLAC, ASF attributes in WMA, and RIFF INFO plus ID3 in WAV.
/// </summary>
public static class TagWriter
{
    static TagWriter()
    {
        TagLib.Id3v2.Tag.DefaultVersion = 3;
        TagLib.Id3v2.Tag.ForceDefaultVersion = true;
    }

    /// <summary>Writes the tags into the file at <paramref name="path"/>; throws an <see cref="IOException"/> with a Turkish message on failure.</summary>
    public static void Write(string path, RecordingTags tags)
    {
        try
        {
            using var file = TagLib.File.Create(path);
            var wanted = TagTypesFor(path);
            PrepareTags(file, wanted);
            ApplyFields(file.Tag, tags);
            if (wanted != TagLib.TagTypes.None)
            {
                // Keep only the tags this format is read with. Setting fields through file.Tag also
                // fills ID3v1 in MP3 (no Turkish letters) and MovieID plus a DivX trailer in WAV.
                file.RemoveTags(TagLib.TagTypes.AllTags & ~wanted);
            }

            file.Save();
        }
        catch (Exception ex) when (ex is TagLib.CorruptFileException or TagLib.UnsupportedFormatException
                                       or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new IOException(Texts.Format("Tags_WriteFailed", Path.GetFileName(path), ex.Message), ex);
        }
    }

    private static void PrepareTags(TagLib.File file, TagLib.TagTypes wanted)
    {
        if (wanted != TagLib.TagTypes.None)
        {
            foreach (var type in Enum.GetValues<TagLib.TagTypes>().Where(type =>
                type is not (TagLib.TagTypes.None or TagLib.TagTypes.AllTags or TagLib.TagTypes.FlacMetadata)
                && wanted.HasFlag(type)))
            {
                file.GetTag(type, create: true);
            }
        }

        if (file.GetTag(TagLib.TagTypes.Id3v2) is TagLib.Id3v2.Tag id3)
        {
            id3.Version = 3;
        }
    }

    // file.Tag combines every tag in the file, so each field reaches all of them.
    private static void ApplyFields(TagLib.Tag tag, RecordingTags tags)
    {
        if (Clean(tags.Title) is { } title) tag.Title = title;
        if (Clean(tags.Artist) is { } artist)
        {
            tag.Performers = [artist];
            tag.AlbumArtists = [artist];
        }

        if (Clean(tags.Album) is { } album) tag.Album = album;
        if (tags.Track is { } track) tag.Track = track;
        if (tags.Year is { } year) tag.Year = year;
        if (Clean(tags.Genre) is { } genre) tag.Genres = [genre];
        if (Clean(tags.Comment) is { } comment) tag.Comment = comment;
        ApplyCover(tag, tags);
    }

    private static void ApplyCover(TagLib.Tag tag, RecordingTags tags)
    {
        if (Clean(tags.CoverImagePath) is not { } cover || !File.Exists(cover)) return;
        tag.Pictures = [new TagLib.Picture(cover) { Type = TagLib.PictureType.FrontCover }];
    }

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim();
    }

    /// <summary>The tags each format is read with; FLAC keeps its picture blocks in FlacMetadata.</summary>
    private static TagLib.TagTypes TagTypesFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp3" => TagLib.TagTypes.Id3v2,
        ".flac" => TagLib.TagTypes.Xiph | TagLib.TagTypes.FlacMetadata,
        ".wma" => TagLib.TagTypes.Asf,
        ".m4a" => TagLib.TagTypes.Apple,
        ".wav" => TagLib.TagTypes.RiffInfo | TagLib.TagTypes.Id3v2,
        _ => TagLib.TagTypes.None,
    };

    private static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);
}
