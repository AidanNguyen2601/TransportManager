use utf8; use open qw(:std :utf8); use strict;
my ($vi, $en, $extra, $pat, $out) = @ARGV;
sub rd { open my $h, '<:utf8', shift or die; my @l = <$h>; chomp @l; s/\r$// for @l; return @l }
my @v = rd($vi); my @e = rd($en); die "lệch số dòng" unless @v == @e;
my %d; for my $i (0..$#v) { $d{$v[$i]} = $e[$i] if $v[$i] ne $e[$i] }
for (rd($extra)) { my ($a, $b) = split /\t/; $d{$a} = $b }
my @p = map { [split /\t/] } rd($pat);
sub js { my $s = shift; $s =~ s/\\/\\\\/g; $s =~ s/"/\\"/g; return "\"$s\"" }
open my $o, '>:utf8', $out or die;
print $o "{\n  \"exact\": {\n", join(",\n", map { "    " . js($_) . ": " . js($d{$_}) } sort keys %d), "\n  },\n";
print $o "  \"patterns\": [\n", join(",\n", map { "    [" . js($_->[0]) . ", " . js($_->[1]) . "]" } @p), "\n  ]\n}\n";
print scalar(keys %d), " câu, ", scalar(@p), " mẫu\n";
