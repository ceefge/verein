// Baut die signierte Release-APK: cap sync, dann Gradle-Wrapper je nach System.
import { execSync } from 'node:child_process';
const run = (cmd, cwd) => execSync(cmd, { stdio: 'inherit', cwd });
run('npx cap sync android');
run(process.platform === 'win32' ? '.\\gradlew.bat assembleRelease' : './gradlew assembleRelease', 'android');
