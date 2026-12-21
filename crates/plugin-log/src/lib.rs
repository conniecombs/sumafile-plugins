//! Per-process diagnostics forwarded by the SumaFile host to plugins.log.
use log::{Level, LevelFilter, Log, Metadata, Record};
use std::io::{self, Write};

pub struct StderrLogger(pub &'static str);

impl StderrLogger {
    /// Use the caller's binary name as the prefix. Leave any existing logger alone.
    pub fn install(&'static self) {
        if log::set_logger(self).is_ok() {
            log::set_max_level(LevelFilter::Warn);
        }
    }

    fn write_record(&self, record: &Record<'_>, mut output: impl Write) {
        if self.enabled(record.metadata()) {
            let _ = writeln!(output, "{}: [{}] {}", self.0, record.level(), record.args());
        }
    }
}

impl Log for StderrLogger {
    fn enabled(&self, metadata: &Metadata<'_>) -> bool {
        metadata.level() <= Level::Warn
    }

    fn log(&self, record: &Record<'_>) {
        self.write_record(record, io::stderr().lock());
    }

    fn flush(&self) {}
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn forwards_only_warnings_and_errors_with_the_callers_prefix() {
        let logger = StderrLogger("example-backend");
        let mut output = Vec::new();
        for level in [
            Level::Trace,
            Level::Debug,
            Level::Info,
            Level::Warn,
            Level::Error,
        ] {
            let record = Record::builder()
                .level(level)
                .args(format_args!("details"))
                .build();
            logger.write_record(&record, &mut output);
        }
        assert_eq!(
            output,
            b"example-backend: [WARN] details\nexample-backend: [ERROR] details\n"
        );
    }

    #[test]
    fn repeated_install_preserves_the_existing_logger_and_filter() {
        static FIRST: StderrLogger = StderrLogger("first");
        FIRST.install();
        assert_eq!(log::max_level(), LevelFilter::Warn);
        log::set_max_level(LevelFilter::Error);
        StderrLogger("second").install();
        assert_eq!(log::max_level(), LevelFilter::Error);
        assert!(std::ptr::addr_eq(log::logger(), &FIRST));
    }
}
