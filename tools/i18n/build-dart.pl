# Tạo mobile/transport_app/lib/i18n_data.dart từ từ điển web (en.json) và câu riêng của app (app-extra.tsv).
# perl tools/i18n/build-dart.pl src/TransportManager.Web/wwwroot/i18n/en.json tools/i18n/app-extra.tsv mobile/transport_app/lib/i18n_data.dart
use utf8; use open qw(:std :utf8); use strict;
my ($json, $extra, $out) = @ARGV;
open my $h, '<:utf8', $json or die; local $/; my $j = <$h>; close $h;
my (%d, @p);
my ($ex) = $j =~ /"exact":\s*\{(.*?)\n  \}/s;
while ($ex =~ /^\s*"((?:[^"\\]|\\.)*)":\s*"((?:[^"\\]|\\.)*)"/mg) { my ($k, $v) = ($1, $2); s/\\"/"/g, s/\\\\/\\/g for $k, $v; $d{$k} = $v }
my ($pa) = $j =~ /"patterns":\s*\[(.*?)\n  \]/s;
while ($pa =~ /\[\s*"((?:[^"\\]|\\.)*)",\s*"((?:[^"\\]|\\.)*)"\s*\]/g) { my ($k, $v) = ($1, $2); s/\\"/"/g, s/\\\\/\\/g for $k, $v; push @p, [$k, $v] }
open my $e, '<:utf8', $extra or die; local $/ = "\n";
while (my $l = <$e>) { chomp $l; $l =~ s/\r$//; next unless $l =~ /\t/; my ($k, $v) = split /\t/, $l, 2; $d{$k} = $v }
sub dq { my $s = shift; $s =~ s/\\/\\\\/g; $s =~ s/'/\\'/g; $s =~ s/\$/\\\$/g; $s =~ s/\n/\\n/g; return "'$s'" }
open my $o, '>:utf8', $out or die;
print $o "// Tạo tự động bởi tools/i18n/build-dart.pl từ từ điển web và tools/i18n/app-extra.tsv. Không sửa tay.\n// ignore_for_file: lines_longer_than_80_chars\n\n";
print $o "const Map<String, String> enExact = {\n", join("", map { "  " . dq($_) . ": " . dq($d{$_}) . ",\n" } sort keys %d), "};\n\n";
print $o "const List<List<String>> enPatterns = [\n", join("", map { "  [" . dq($_->[0]) . ", " . dq($_->[1]) . "],\n" } @p), "];\n";
print scalar(keys %d), " câu, ", scalar(@p), " mẫu\n";
