import hashlib
import json
import logging
import os
import re
import shutil
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path

try:
    from dotenv import load_dotenv  # type: ignore
    load_dotenv(Path(__file__).parent / ".env")
except Exception:
    pass


PROJECT_ROOT = Path(__file__).parent.parent
BACKUPS_ROOT = PROJECT_ROOT / "Backups"
BACKUP_DATA_DIR = BACKUPS_ROOT / "data"
BACKUP_LOG_DIR = BACKUPS_ROOT / "Logs"
SAFE_DB_NAME_RE = re.compile(r"^[A-Za-z0-9_]{3,64}$")


def setup_logging():
    """Setup logging directory and configuration"""
    try:
        BACKUP_LOG_DIR.mkdir(parents=True, exist_ok=True)

        logging.basicConfig(
            filename=BACKUP_LOG_DIR / f"db_backup_{datetime.now().strftime('%Y-%m-%d')}.log",
            level=logging.INFO,
            format="%(asctime)s - %(levelname)s - %(message)s"
        )
        return True
    except Exception as e:
        print(f"Error setting up logging: {str(e)}")
        return False


setup_logging()


def _sanitize_error(message, password=None):
    """Ensure credentials and secrets never leak into logs or API responses."""
    if not message:
        return "Unknown error"
    sanitized = str(message)
    if password:
        sanitized = sanitized.replace(password, "[REDACTED]")
    sanitized = re.sub(r"(--password=)[^\s]+", r"\1[REDACTED]", sanitized, flags=re.IGNORECASE)
    sanitized = re.sub(r"(Password=)[^;]+", r"\1[REDACTED]", sanitized, flags=re.IGNORECASE)
    sanitized = re.sub(r"(AccountKey=)[^;]+", r"\1[REDACTED]", sanitized, flags=re.IGNORECASE)
    return sanitized.strip()


def _find_mysql_tool(tool_name):
    """Find a MySQL CLI executable (mysqldump or mysql)."""
    tool_path = shutil.which(tool_name)
    if tool_path:
        logging.info(f"Found {tool_name} in PATH: {tool_path}")
        return tool_path

    exe = f"{tool_name}.exe" if os.name == "nt" else tool_name
    common_paths = [
        rf"C:\Program Files\MySQL\MySQL Server 8.0\bin\{exe}",
        rf"C:\Program Files\MySQL\MySQL Server 8.4\bin\{exe}",
        rf"C:\Program Files\MySQL\MySQL Server 5.7\bin\{exe}",
        rf"C:\Program Files (x86)\MySQL\MySQL Community Server 8.0\bin\{exe}",
        rf"C:\Program Files (x86)\MySQL\MySQL Community Server 5.7\bin\{exe}",
        rf"C:\Program Files\MySQL\MySQL Workbench 8.0\{exe}",
    ]

    for path in common_paths:
        if Path(path).exists():
            logging.info(f"Found {tool_name} at: {path}")
            return path

    logging.error(f"{tool_name} not found in PATH or common installation directories")
    return None


def find_mysqldump():
    """Find mysqldump executable path"""
    return _find_mysql_tool("mysqldump")


def find_mysql():
    """Find mysql client executable path"""
    return _find_mysql_tool("mysql")


def load_connection_string():
    """Load connection string from environment or appsettings.json"""
    try:
        env_conn = os.getenv("ConnectionStrings__DefaultConnection")
        if env_conn and env_conn.strip():
            logging.info("Connection string loaded from environment variable")
            return env_conn.strip()

        config_paths = [
            PROJECT_ROOT / "appsettings.json",
            Path(__file__).parent / "appsettings.json",
            Path.cwd() / "appsettings.json",
        ]

        for config_path in config_paths:
            if config_path.exists():
                try:
                    with open(config_path, "r", encoding="utf-8-sig") as f:
                        file_content = f.read()

                    if not file_content.strip():
                        logging.warning(f"Config file is empty: {config_path}")
                        continue

                    config = json.loads(file_content)
                    conn_string = config.get("ConnectionStrings", {}).get("DefaultConnection")

                    if conn_string:
                        logging.info(f"Connection string loaded successfully from {config_path.name}")
                        return conn_string
                except json.JSONDecodeError as je:
                    logging.error(f"JSON decode error in {config_path.name}: {str(je)}")
                    continue
                except Exception as e:
                    logging.error(f"Error reading {config_path.name}: {str(e)}")
                    continue

        logging.error("Connection string not found in environment or appsettings.json")
        return None
    except Exception as e:
        logging.error(f"Error loading connection string: {str(e)}")
        return None


def parse_connection_string(con_string):
    """Parse MySQL connection string without logging credential values"""
    parts = {}
    for item in con_string.split(";"):
        item = item.strip()
        if "=" in item:
            key, value = item.split("=", 1)
            parts[key.strip()] = value.strip()

    logging.info(f"Parsed connection string keys: {list(parts.keys())}")
    return parts


def _compute_file_sha256(file_path):
    sha256 = hashlib.sha256()
    with open(file_path, "rb") as handle:
        for chunk in iter(lambda: handle.read(65536), b""):
            sha256.update(chunk)
    return sha256.hexdigest()


def _extract_db_params(db_config):
    host = db_config.get("Server", db_config.get("Host", "localhost"))
    port = str(db_config.get("port", db_config.get("Port", "3306")))
    user = db_config.get("User", db_config.get("Uid", db_config.get("User Id", "root")))
    password = db_config.get("Password", db_config.get("Pwd", ""))
    database = db_config.get("Database", "PrinTrack_clientdb")
    return host, port, user, password, database


def backup_database(db_config):
    """Execute database backup using mysqldump"""
    host, port, user, password, database = _extract_db_params(db_config)
    try:
        mysqldump_path = find_mysqldump()
        if not mysqldump_path:
            error_msg = "mysqldump not found. Please ensure MySQL Server is installed with command-line tools."
            logging.error(error_msg)
            return {"success": False, "error": error_msg}

        BACKUP_DATA_DIR.mkdir(parents=True, exist_ok=True)

        timestamp = datetime.now().strftime("%Y%m%d_%H%M%S")
        backup_file = BACKUP_DATA_DIR / f"{database}_backup_{timestamp}.sql"

        logging.info(f"Preparing backup for database '{database}' on {host}:{port}")

        cmd = [
            mysqldump_path,
            f"--user={user}",
            f"--host={host}",
            f"--port={port}",
            "--single-transaction",
            "--quick",
            "--lock-tables=false",
            database,
        ]

        # Pass password via MYSQL_PWD environment variable instead of process command line
        env = os.environ.copy()
        if password:
            env["MYSQL_PWD"] = password

        with open(backup_file, "wb") as backup_file_handle:
            result = subprocess.run(
                cmd,
                stdout=backup_file_handle,
                stderr=subprocess.PIPE,
                env=env,
            )

        if result.returncode != 0:
            if backup_file.exists():
                try:
                    backup_file.unlink()
                except OSError:
                    pass
            stderr_text = result.stderr.decode("utf-8", errors="replace") if result.stderr else ""
            error_msg = _sanitize_error(stderr_text or "mysqldump exited with non-zero status", password)
            logging.error(f"Backup failed with return code {result.returncode}: {error_msg}")
            return {"success": False, "error": error_msg}

        if backup_file.exists() and backup_file.stat().st_size > 0:
            file_size_bytes = backup_file.stat().st_size
            file_size_mb = file_size_bytes / (1024 * 1024)
            sha256_hex = _compute_file_sha256(backup_file)
            logging.info(
                f"Database backup successful: file={backup_file.name}, "
                f"size_bytes={file_size_bytes}, sha256={sha256_hex}"
            )
            return {
                "success": True,
                "file": backup_file.name,
                "file_path": str(backup_file.resolve()),
                "timestamp": timestamp,
                "size_mb": round(file_size_mb, 2),
                "size_bytes": file_size_bytes,
                "sha256": sha256_hex,
            }

        if backup_file.exists():
            try:
                backup_file.unlink()
            except OSError:
                pass
        logging.error("Backup file was not created or is empty")
        return {"success": False, "error": "Backup file was not created or is empty"}

    except Exception as e:
        error_msg = _sanitize_error(str(e), password)
        logging.error(f"Unexpected error during backup: {error_msg}")
        return {"success": False, "error": error_msg}


def verify_restore_sql(sql_file_path, test_db_name=None):
    """
    Safely verify a SQL backup by restoring it into a separate temporary test database,
    validating tables and read queries, and dropping the temporary test database.
    Never overwrites the live production database.
    """
    started_at = datetime.now(timezone.utc).isoformat()
    logging.info("=" * 50)
    logging.info("Restore Verification Started")

    conn_string = load_connection_string()
    if not conn_string:
        error_msg = "Connection string not configured"
        logging.error(f"Restore verification failed: {error_msg}")
        return {"success": False, "timestamp": started_at, "error": error_msg}

    db_config = parse_connection_string(conn_string)
    host, port, user, password, live_database = _extract_db_params(db_config)

    try:
        if not sql_file_path:
            return {"success": False, "timestamp": started_at, "error": "Backup SQL file path is required."}

        resolved_sql = Path(sql_file_path).resolve()
        resolved_backups_root = BACKUPS_ROOT.resolve()
        try:
            resolved_sql.relative_to(resolved_backups_root)
        except ValueError:
            return {
                "success": False,
                "timestamp": started_at,
                "error": "Restore file path must reside within the Backups directory.",
            }

        if not resolved_sql.exists() or not resolved_sql.is_file() or resolved_sql.stat().st_size == 0:
            return {
                "success": False,
                "timestamp": started_at,
                "error": "Backup SQL file does not exist or is empty.",
            }

        mysql_path = find_mysql()
        if not mysql_path:
            return {
                "success": False,
                "timestamp": started_at,
                "error": "mysql client executable not found.",
            }

        if not test_db_name:
            configured_test_db = os.getenv("BACKUP_RESTORE_TEST_DB", "").strip()
            if configured_test_db:
                test_db_name = configured_test_db
            else:
                ts = datetime.now().strftime("%Y%m%d_%H%M%S")
                test_db_name = f"{live_database}_restore_test_{ts}"

        if not SAFE_DB_NAME_RE.match(test_db_name):
            return {
                "success": False,
                "timestamp": started_at,
                "error": "Invalid test database name.",
            }

        if test_db_name.lower() == live_database.lower():
            error_msg = "Refusing to run restore verification against the live production database."
            logging.error(error_msg)
            return {"success": False, "timestamp": started_at, "error": error_msg}

        env = os.environ.copy()
        if password:
            env["MYSQL_PWD"] = password

        base_cmd = [
            mysql_path,
            f"--user={user}",
            f"--host={host}",
            f"--port={port}",
        ]

        created_db = False
        try:
            # Step 1: Create isolated test database
            create_sql = (
                f"DROP DATABASE IF EXISTS `{test_db_name}`; "
                f"CREATE DATABASE `{test_db_name}` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;"
            )
            create_res = subprocess.run(
                base_cmd + ["-e", create_sql],
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                env=env,
            )
            if create_res.returncode != 0:
                err = _sanitize_error(create_res.stderr.decode("utf-8", errors="replace"), password)
                logging.error(f"Failed to create restore test database '{test_db_name}': {err}")
                return {
                    "success": False,
                    "test_database": test_db_name,
                    "timestamp": started_at,
                    "error": f"Could not create test database: {err}",
                }
            created_db = True

            # Step 2: Restore SQL dump into isolated test database
            with open(resolved_sql, "rb") as sql_handle:
                restore_res = subprocess.run(
                    base_cmd + [test_db_name],
                    stdin=sql_handle,
                    stdout=subprocess.PIPE,
                    stderr=subprocess.PIPE,
                    env=env,
                )
            if restore_res.returncode != 0:
                err = _sanitize_error(restore_res.stderr.decode("utf-8", errors="replace"), password)
                logging.error(f"SQL restore into '{test_db_name}' failed: {err}")
                return {
                    "success": False,
                    "test_database": test_db_name,
                    "timestamp": started_at,
                    "error": f"SQL restore failed: {err}",
                }

            # Step 3: Verify restored tables exist and core tables are queryable
            tables_res = subprocess.run(
                base_cmd + ["-N", "-B", "-D", test_db_name, "-e", "SHOW TABLES;"],
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                env=env,
            )
            if tables_res.returncode != 0:
                err = _sanitize_error(tables_res.stderr.decode("utf-8", errors="replace"), password)
                logging.error(f"Failed listing tables in '{test_db_name}': {err}")
                return {
                    "success": False,
                    "test_database": test_db_name,
                    "timestamp": started_at,
                    "error": f"Verification query failed: {err}",
                }

            restored_tables = [
                line.strip()
                for line in tables_res.stdout.decode("utf-8", errors="replace").splitlines()
                if line.strip()
            ]
            if not restored_tables:
                return {
                    "success": False,
                    "test_database": test_db_name,
                    "tables_restored": 0,
                    "timestamp": started_at,
                    "error": "Restored test database contains no tables.",
                }

            restored_lower = {t.lower(): t for t in restored_tables}
            core_candidates = ["users", "inventory", "sales", "categories"]
            verified_counts = {}
            for table_key in core_candidates:
                actual_name = restored_lower.get(table_key)
                if actual_name:
                    count_res = subprocess.run(
                        base_cmd + ["-N", "-B", "-D", test_db_name, "-e", f"SELECT COUNT(*) FROM `{actual_name}`;"],
                        stdout=subprocess.PIPE,
                        stderr=subprocess.PIPE,
                        env=env,
                    )
                    if count_res.returncode != 0:
                        err = _sanitize_error(count_res.stderr.decode("utf-8", errors="replace"), password)
                        return {
                            "success": False,
                            "test_database": test_db_name,
                            "timestamp": started_at,
                            "error": f"Failed querying restored table '{actual_name}': {err}",
                        }
                    count_str = count_res.stdout.decode("utf-8", errors="replace").strip()
                    verified_counts[actual_name] = int(count_str) if count_str.isdigit() else 0

            logging.info(
                f"Restore verification succeeded on isolated DB '{test_db_name}': "
                f"{len(restored_tables)} tables restored, counts={verified_counts}"
            )
            return {
                "success": True,
                "test_database": test_db_name,
                "tables_restored": len(restored_tables),
                "verified_tables": verified_counts,
                "timestamp": started_at,
            }
        finally:
            if created_db:
                drop_res = subprocess.run(
                    base_cmd + ["-e", f"DROP DATABASE IF EXISTS `{test_db_name}`;"],
                    stdout=subprocess.PIPE,
                    stderr=subprocess.PIPE,
                    env=env,
                )
                if drop_res.returncode != 0:
                    err = _sanitize_error(drop_res.stderr.decode("utf-8", errors="replace"), password)
                    logging.warning(f"Failed to drop temporary test database '{test_db_name}': {err}")
                else:
                    logging.info(f"Dropped temporary test database '{test_db_name}'")

    except Exception as e:
        error_msg = _sanitize_error(str(e), password)
        logging.error(f"Unexpected error during restore verification: {error_msg}")
        return {"success": False, "timestamp": started_at, "error": error_msg}


def cleanup_old_backups(days_to_keep=None, min_keep=None):
    """Remove expired local backups while always keeping recent valid backups."""
    try:
        if days_to_keep is None:
            days_to_keep = int(os.getenv("BACKUP_RETENTION_DAYS", "90"))
        if min_keep is None:
            min_keep = int(os.getenv("BACKUP_MIN_RETAINED_BACKUPS", "3"))

        if days_to_keep < 1:
            days_to_keep = 90
        if min_keep < 1:
            min_keep = 1

        if not BACKUP_DATA_DIR.exists():
            logging.info("Backup directory does not exist, skipping cleanup")
            return 0

        cutoff_time = datetime.now().timestamp() - (days_to_keep * 86400)

        candidates = [
            f for f in BACKUP_DATA_DIR.iterdir()
            if f.is_file() and (f.name.endswith(".sql") or f.name.endswith(".sql.enc")) and f.stat().st_size > 0
        ]
        # Sort newest first so the most recent valid backups are never deleted
        candidates.sort(key=lambda p: p.stat().st_mtime, reverse=True)

        deleted_count = 0
        for index, backup_file in enumerate(candidates):
            if index < min_keep:
                continue
            if backup_file.stat().st_mtime < cutoff_time:
                try:
                    backup_file.unlink()
                    deleted_count += 1
                    logging.info(f"Deleted expired local backup: {backup_file.name}")
                except Exception as e:
                    logging.warning(f"Could not delete {backup_file.name}: {str(e)}")

        if deleted_count > 0:
            logging.info(f"Local cleanup complete: {deleted_count} expired backups removed")

        return deleted_count
    except Exception as e:
        logging.error(f"Cleanup failed: {str(e)}")
        return 0


def main():
    """Main backup orchestration"""
    logging.info("=" * 50)
    logging.info("Database Backup Started")
    logging.info("=" * 50)

    try:
        conn_string = load_connection_string()

        if not conn_string:
            error_msg = "Connection string not configured in appsettings.json"
            logging.error(error_msg)
            return {"success": False, "error": error_msg}

        db_config = parse_connection_string(conn_string)

        if not db_config.get("Database"):
            error_msg = "Database name not specified in connection string"
            logging.error(error_msg)
            return {"success": False, "error": error_msg}

        result = backup_database(db_config)

        if result.get("success"):
            cleanup_old_backups()

        logging.info("=" * 50)
        logging.info("Database Backup Completed")
        logging.info("=" * 50)
        return result

    except Exception as e:
        logging.error(f"Fatal error: {_sanitize_error(str(e))}")
        return {"success": False, "error": _sanitize_error(str(e))}


if __name__ == "__main__":
    if len(sys.argv) >= 3 and sys.argv[1] == "--verify-restore":
        custom_db = sys.argv[3] if len(sys.argv) >= 4 else None
        res = verify_restore_sql(sys.argv[2], custom_db)
        print(json.dumps(res))
        sys.exit(0 if res.get("success") else 1)

    result = main()
    print(json.dumps(result))
    sys.exit(0 if result.get("success") else 1)
