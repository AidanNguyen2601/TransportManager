use utf8; use open qw(:std :utf8); use strict;
my %have; { open my $h, '<:utf8', shift @ARGV or die; local $/; my $j = <$h>; while ($j =~ /^\s*"((?:[^"\\]|\\.)*)":/mg) { my $k = $1; $k =~ s/\\"/"/g; $have{$k} = 1 } }
my %s; my $vn = qr/[\x{00C0}-\x{1EF9}\x{0110}\x{0111}]/;
for my $f (@ARGV) { open my $h, '<:utf8', $f or next;
  while (my $l = <$h>) { next if $l =~ m{^\s*//};
    while ($l =~ /(?="([^"\n]*)")/g) { my $t = $1; next unless $t =~ $vn; next if $t =~ /[<>{}]|=>|\@\(|\?\s|\bnew\b|\);|\(\)/ || length($t) > 200; $t =~ s/^\s+|\s+$//g; $s{$t}++ if $t ne '' && !$have{$t} }
  } }
print "$_\n" for sort keys %s;
