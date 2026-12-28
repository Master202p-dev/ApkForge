package com.apkforge.studio;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;

import java.io.File;
import java.io.FileNotFoundException;
import java.io.IOException;
import java.util.Locale;

/**
 * Lightweight, zero-dependency ContentProvider to share and install generated APKs
 * safely via content:// URIs on Android 7 through Android 16+.
 */
public final class ApkFileProvider extends ContentProvider {

    public static final String AUTHORITY = "com.apkforge.studio.fileprovider";

    public static Uri uriForExportFile(String relativePath) {
        String clean = relativePath.replace('\\', '/');
        while (clean.startsWith("/")) clean = clean.substring(1);
        return new Uri.Builder()
                .scheme("content")
                .authority(AUTHORITY)
                .appendEncodedPath(clean)
                .build();
    }

    private File resolveSafeFile(Uri uri) throws FileNotFoundException {
        if (getContext() == null) throw new FileNotFoundException("No context");
        File exportsRoot = new File(getContext().getFilesDir(), "exports");
        String rel = uri.getPath();
        if (rel == null) throw new FileNotFoundException("Missing path");
        while (rel.startsWith("/")) rel = rel.substring(1);
        File target = new File(exportsRoot, rel);
        try {
            String rootCanon = exportsRoot.getCanonicalPath() + File.separator;
            String targetCanon = target.getCanonicalPath();
            if (!targetCanon.startsWith(rootCanon) || !target.isFile()) {
                throw new FileNotFoundException("Blocked path");
            }
            return target;
        } catch (IOException e) {
            throw new FileNotFoundException(e.getMessage());
        }
    }

    @Override
    public boolean onCreate() {
        return true;
    }

    @Override
    public Cursor query(Uri uri, String[] projection, String selection, String[] selectionArgs, String sortOrder) {
        try {
            File f = resolveSafeFile(uri);
            String[] cols = (projection != null && projection.length > 0)
                    ? projection
                    : new String[]{OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE};
            MatrixCursor c = new MatrixCursor(cols, 1);
            Object[] row = new Object[cols.length];
            for (int i = 0; i < cols.length; i++) {
                if (OpenableColumns.DISPLAY_NAME.equals(cols[i])) row[i] = f.getName();
                else if (OpenableColumns.SIZE.equals(cols[i])) row[i] = f.length();
            }
            c.addRow(row);
            return c;
        } catch (FileNotFoundException e) {
            return new MatrixCursor(new String[]{OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE}, 0);
        }
    }

    @Override
    public String getType(Uri uri) {
        String path = uri.getPath() == null ? "" : uri.getPath().toLowerCase(Locale.ROOT);
        if (path.endsWith(".apk")) return "application/vnd.android.package-archive";
        if (path.endsWith(".zip")) return "application/zip";
        return "application/octet-stream";
    }

    @Override
    public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        File f = resolveSafeFile(uri);
        return ParcelFileDescriptor.open(f, ParcelFileDescriptor.MODE_READ_ONLY);
    }

    @Override public Uri insert(Uri uri, ContentValues values) { throw new UnsupportedOperationException(); }
    @Override public int delete(Uri uri, String selection, String[] selectionArgs) { throw new UnsupportedOperationException(); }
    @Override public int update(Uri uri, ContentValues values, String selection, String[] selectionArgs) { throw new UnsupportedOperationException(); }
}
