import test from 'node:test'
import assert from 'node:assert/strict'
import path from 'node:path'
import os from 'node:os'
import fs from 'node:fs'
import { assess, classify } from '../src/classify.js'
import { config } from '../src/config.js'
import { normalize } from '../src/adapters.js'

const cfg = config({})
function fixture(t) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(),'notnow commands '))
  t.after(()=>fs.rmSync(dir,{recursive:true,force:true}))
  const write = (name,data) => {
    const file = path.join(dir,name)
    fs.mkdirSync(path.dirname(file),{recursive:true})
    fs.writeFileSync(file,typeof data === 'string' ? data : JSON.stringify(data))
  }
  return {dir,write,check:(kind,...commands)=>{
    for (const command of commands) assert.equal(classify('Shell',{command},cfg,dir),kind,command)
  }}
}

test('build scope, parallelism and compute workloads',t=>{
  const {check} = fixture(t)
  check('heavy','npx next build','pnpm exec vite build','bunx webpack --mode production','yarn vite build',
    'bun build index.ts --minify','pnpm -r run build','npm run build --workspaces','cargo build',
    'cargo test --workspace','cargo tauri build','pnpm tauri build','cargo test -j8','cargo build --release -j1',
    '.\\gradlew.bat :app:assembleRelease','gradle build','gradle test --max-workers=6','mvnw -T 1C verify',
    'mvn clean package','dotnet build','dotnet publish App.csproj','dotnet test -m:8','MSBuild.exe App.sln /m',
    'cmake --build out --parallel','make -j','ninja -C out','docker buildx build .',
    'docker compose up --build','docker-compose build','python -m build','python -m pytest -n auto','py -3 -m pytest -n4',
    'pytest --numprocesses=8','ffmpeg -i clip.mkv -c:v libx264 out.mp4','blender -b scene.blend -a',
    'blender --background scene.blend --render-frame 1','playwright test --workers=8','node --test --test-concurrency=8')
  check('safe','cargo check','cargo build -p one','cargo build -j 1','cargo test --lib','gradle test --tests One',
    'gradle build --max-workers 1','mvn test -Dtest=One','dotnet test --no-build --filter One',
    'dotnet build App.csproj -m:1','msbuild /m:1 App.sln','cmake -S . -B out','cmake --build out --parallel 1',
    'make -j2','ninja -n','ninja -j 1','docker logs app','docker compose config','pytest one.py','pytest -n 0',
    'python -m pytest -n 1','python -m compileall -h','ffmpeg -version','ffmpeg -i clip.mkv -c copy out.mkv',
    'blender --version','vite --help','next dev','npm run build','yarn lint','some-tool build -j64',
    'git log --grep="chrome.exe"','rg "docker build"','Get-Content build.log','node --test')
  check('headless','playwright test foo.spec.ts --workers=1','chromium --headless=new')
  check('browser','npx playwright test --headed --workers=10')
  check('capture','ffmpeg -f gdigrab -i desktop out.mkv')
})

test('scripts expand only as data with bounded recursion and per-call metadata', t=>{
  const {dir,write,check} = fixture(t)
  write('package.json',{scripts:{bundle:'npm run nested',nested:'vite build',build:'tsc --noEmit',
    verify:'node --test',preverify:'cargo build --release',loop:'npm run loop',danger:'echo test > executed && next build',
    web:'playwright test',postinstall:'webpack --mode production',A:'cargo test',a:'git diff'}})
  check('heavy','npm run bundle','pnpm bundle','yarn run bundle','bun run bundle','npm run verify',
    'npm run danger','npm ci','npm run A -- -j 8','npm run web -- --workers=8')
  assert.equal(fs.existsSync(path.join(dir,'executed')),false)
  check('safe','npm run loop','npm run build','npm run a','npm ci --ignore-scripts')
  check('browser','npm run web -- --headed')
  write('package.json','{')
  check('safe','npm run bundle')
  write('sub dir/package.json',{scripts:{bundle:'pnpm exec next build'}})
  check('heavy','cd "sub dir" && yarn bundle','npm --prefix "sub dir" run bundle')
  const payload = {cwd:dir,tool_name:'Bash',tool_input:{cmd:'npm run bundle',workdir:'sub dir'}}
  assert.equal(normalize('codex','PreToolUse',payload,cfg).request.kind,'heavy')
  assert.equal(normalize('cursor','preToolUse',{cwd:dir,tool_name:'Shell',
    tool_input:{command:'yarn bundle',working_directory:'sub dir'}},cfg).request.kind,'heavy')
  const result = normalize('copilot','preToolUse',{cwd:path.join(dir,'sub dir'),toolName:'powershell',
    toolArgs:JSON.stringify({command:'npm run bundle'})},cfg)
  assert.equal(result.request.kind,'heavy')
  assert.ok(!JSON.stringify(result.request).includes('next build'))
})

test('read bounded settings with explicit worker overrides',t=>{
  const {write,check}=fixture(t)
  write('gradle.properties','org.gradle.parallel=true\n')
  write('.cargo/config.toml','[build]\njobs = 8')
  write('pyproject.toml','[tool.pytest.ini_options]\naddopts = "-n auto"')
  write('.mvn/maven.config','-T4')
  write('out/CMakeCache.txt','CMAKE_GENERATOR:INTERNAL=Ninja')
  write('Directory.Build.props','<BuildInParallel>true</BuildInParallel>')
  check('heavy','gradle test','cargo test','python -m pytest','mvn test','cmake --build out','dotnet build App.csproj')
  check('safe','gradle test --no-parallel','cargo test --jobs=1','pytest -n0','mvn test -T1',
    'cmake --build out -j1','dotnet build App.csproj /m:1')
})

test('compound shells preserve visible actions and ignore quoted prose',t=>{
  const {check,dir}=fixture(t)
  check('heavy','git status && cargo build --release','echo ok; make -j 12 | tee log','git diff\nvite build',
    'git status || docker build .','bash -lc "git diff && ninja"','pwsh -Command "pytest -n auto"',
    'cmd.exe /c npm run build:heavy','CARGO_BUILD_JOBS=5 cargo test','& "C:\\Program Files\\Rust\\cargo.exe" build --release',
    ['bash','-c','echo ok && make -j8'],'notnow manage C:\\bin\\ffmpeg.exe -i in.mkv out.mp4')
  check('safe','echo "a && docker build ."','git commit -m "fix: cargo build --release"')
  check('browser','cargo build --release && start https://example.org','chrome --headless && firefox')
  check('headless','git status && chromium --headless')
  assert.match(assess('Bash','cargo build',cfg,dir).alternative,/cargo check/)
})
