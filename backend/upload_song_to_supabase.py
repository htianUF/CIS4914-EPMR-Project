"""Import Setlist1 metadata and assets; see README.md for setup."""
import configparser
import hashlib
from pathlib import Path
import re
import sys

SOURCE = Path(__file__).resolve().parents[1] / 'Setlists' / 'Setlist1'


def read_song(folder):
    config = configparser.ConfigParser(interpolation=None)
    with (folder / 'song.ini').open(encoding='utf-8-sig') as stream:
        config.read_file(stream)
    metadata = config['song']
    name = metadata.get('name', '').strip()
    if not name:
        raise ValueError(f'{folder.name}: missing song name')
    row = {'name': name, 'song_ini': None}
    for key in ('artist', 'album', 'genre'):
        row[key] = metadata.get(key, '').strip() or None
    for target, source in (('year', 'year'), ('length', 'song_length')):
        value = metadata.get(source, '').strip()
        row[target] = int(value) if value else None
        
    slug = re.sub(r'[^a-z0-9]+', '-', folder.name.lower()).strip('-') or 'song'
    digest = hashlib.sha256(folder.name.encode('utf-8')).hexdigest()[:16]
    prefix = f'nov18/{slug}-{digest}'
    assets = []
    for column, filename, mime in (
        ('notes_chart', 'notes.chart', 'text/plain'),
        ('song_ogg', 'song.ogg', 'audio/ogg'),
    ):
        local = folder / filename
        if not local.is_file() or local.stat().st_size == 0:
            raise ValueError(f'{folder.name}: missing or empty {filename}')
        row[column] = f'{prefix}/{filename}'
        assets.append((local, row[column], mime))
    return row, assets


def import_song(client, bucket, row, assets):
    matches = client.table('Song').select('songID').eq(
        'notes_chart', row['notes_chart']).execute().data
    if len(matches) > 1:
        raise ValueError('Multiple Song rows match this chart path')
    for local, remote, mime in assets:
        with local.open('rb') as stream:
            client.storage.from_(bucket).upload(
                remote, stream, {'content-type': mime, 'upsert': 'true'})
    if matches:
        client.table('Song').update(row).eq('songID', matches[0]['songID']).execute()
        return 'updated'
    client.table('Song').insert(row).execute()
    return 'inserted'


def main():
    try:
        folders = sorted(path for path in SOURCE.iterdir() if path.is_dir())
        if not folders:
            raise ValueError(f'No song folders in {SOURCE}')
        songs = [read_song(folder) for folder in folders]
    except (OSError, ValueError, KeyError, configparser.Error) as error:
        print(f'Validation failed: {error}', file=sys.stderr)
        return 1
    
    from supabase import create_client
    url = input('Supabase project URL (default is http://127.0.0.1:54321): ').strip() or 'http://127.0.0.1:54321'
    key = input('Supabase secret or service_role key (input is visible): ').strip()
    bucket = 'songs'
    client = create_client(url, key)
    failed = 0
    for row, assets in songs:
        try:
            result = import_song(client, bucket, row, assets)
            print(f'{row["name"]}: {result}')
        except Exception as error:
            # Avoid SDK error bodies that might include credentials or headers.
            print(f'{row["name"]}: failed ({type(error).__name__}); check bucket, permissions and connectivity.', file=sys.stderr)
            print("detailed:\n", error)
            failed += 1
    print(f'{len(songs) - failed} succeeded; {failed} failed.')
    return int(failed > 0)


if __name__ == '__main__':
    sys.exit(main())
