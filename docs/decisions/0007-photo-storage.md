# 0007 — Keep photos in a private Cloudflare R2 bucket and redraw them with SkiaSharp

Cloudflare R2 was chosen by the owner on 2026-12-24 (decision C34). The library, the signed addresses and the development folder are proposed with step D6 and accepted when its pull request is merged · Owner — backend maintainers

## Context

A profile has up to four photos. They come from phones as large files with the place where they were taken inside, and are shown many times in lists. Staff check each one first, so a photo must not have an address that works for everybody. The [coding standard](../CODING_STANDARD.md) asks for a maintained library with a fitting licence for work like this.

## Decision

1. **A private R2 bucket, through its S3 interface** with Amazon's official client `AWSSDK.S3` (Apache 2.0). R2 has no charge for traffic, which is most of the cost of pictures. The interface is a standard, so another storage needs new settings and little code.
2. **Addresses that are signed and end after an hour.** Phones load a picture straight from Cloudflare. The API gives an address only to somebody who may see the photo at that moment.
3. **Every picture is drawn anew** with SkiaSharp (MIT), the .NET edition of the library that draws Chrome and Android. This removes the location and everything hidden in the file. Only JPEG, PNG and WebP are read. Two sizes are stored and the original is not.
4. **A folder in development.** `PhotoStorage:Folder` keeps the files on the developer's computer behind addresses signed in the same way. Outside development the API refuses to start with it.
5. **Deletion is noted in the database.** The storage and the database cannot change together, so a trigger notes each key of a deleted row and an hourly job deletes the files until it succeeds.

## Alternatives

| Option | Why not |
| --- | --- |
| Pictures through the API | Every view would pass the API server and cost its traffic and time. |
| A public bucket with random names | An address that got out once would work for ever, also after a block or a removal. |
| Upload from the phone straight to R2 | Unchecked files with their location inside would sit in the storage, and the server would have to fetch them again. |
| Pictures in PostgreSQL | Backups and the database would grow with every picture. |
| ImageSharp | Its licence asks larger companies to pay. SkiaSharp has no such condition. |
| Magick.NET | Reads more than a hundred formats, and each one is a further way in for a harmful file. |
| Cloudflare Images | Resizes by itself, for a monthly price per picture. |

## Tradeoffs

- **An address works until its hour ends**, also after a block or a removal. The next list no longer holds it. Someone who saw a photo could have taken a screenshot as well.
- **SkiaSharp is native code that reads files from strangers.** The accepted formats are few, sizes are limited before any pixel is read, few pictures are worked on at once, and the weekly package check reports known weaknesses. The API should run in a container without extra rights.
- **Work on the server.** One photo takes a fraction of a second of one processor. Fewer pictures than processors are worked on at once, and an account may upload 20 a day.
- **HEIC is not read.** The app sends JPEG.

## Rollout

Migration 029 only adds. The role `wecan_photos` and `ConnectionStrings:WeCanPhotos` are required while the token server is on. Without the R2 settings the API runs, and adding a photo answers 503. The four settings of R2 must be there before people can use it.

## Rollback

Return to the previous API version. Nobody can appear with it, because no photo counts as approved. The bucket and the tables stay for the next attempt.
