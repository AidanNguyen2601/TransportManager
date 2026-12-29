import 'i18n.dart';
import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';

import 'api.dart';
import 'screens/account.dart';
import 'screens/customer.dart';
import 'screens/driver.dart';
import 'screens/login.dart';
import 'screens/manager.dart';

final navigatorKey = GlobalKey<NavigatorState>();

void main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await loadLang();
  await api.load();
  api.onUnauthorized = () => navigatorKey.currentState?.pushAndRemoveUntil(MaterialPageRoute(builder: (_) => const LoginScreen()), (_) => false);
  lang.addListener(() => navigatorKey.currentState?.pushAndRemoveUntil(MaterialPageRoute(builder: (_) => homeFor()), (_) => false));
  runApp(const TransportApp());
}

/// Màn hình đầu tiên theo loại tài khoản.
Widget homeFor() {
  if (api.token == null) return const LoginScreen();
  if (api.user?['mustChangePassword'] == true) return const ChangePasswordScreen(firstLogin: true);
  return switch (api.kind) { 'Driver' => const DriverHome(), 'Customer' => const CustomerHome(), _ => const ManagerHome() };
}

class TransportApp extends StatelessWidget {
  const TransportApp({super.key});

  @override
  Widget build(BuildContext context) {
    const navy = Color(0xFF0D3B66);
    // đổi ngôn ngữ: MaterialApp nhận locale mới; main() mở lại màn hình chính để mọi chữ gọi lại tr()
    return ValueListenableBuilder<String>(valueListenable: lang, builder: (context, l, _) => MaterialApp(
      title: tr('Vận chuyển'),
      navigatorKey: navigatorKey,
      debugShowCheckedModeBanner: false,
      locale: Locale(l),
      supportedLocales: const [Locale('vi'), Locale('en')],
      localizationsDelegates: const [GlobalMaterialLocalizations.delegate, GlobalWidgetsLocalizations.delegate, GlobalCupertinoLocalizations.delegate],
      theme: ThemeData(
        useMaterial3: true,
        fontFamily: 'Inter',
        colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF1565C0), primary: const Color(0xFF1565C0)),
        scaffoldBackgroundColor: const Color(0xFFF4F6F9),
        appBarTheme: const AppBarTheme(backgroundColor: navy, foregroundColor: Colors.white),
        cardTheme: CardThemeData(color: Colors.white, elevation: 0, shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12), side: const BorderSide(color: Color(0xFFE3E7ED)))),
        inputDecorationTheme: const InputDecorationTheme(border: OutlineInputBorder(), filled: true, fillColor: Colors.white),
      ),
      // trên màn hình rộng (mở bằng máy tính) giữ khổ như điện thoại
      builder: (context, child) => ColoredBox(
        color: const Color(0xFFE3E7ED),
        child: Center(child: ConstrainedBox(constraints: const BoxConstraints(maxWidth: 720), child: child)),
      ),
      home: homeFor(),
    ));
  }
}
