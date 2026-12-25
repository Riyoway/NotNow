import fs from 'node:fs'
import path from 'node:path'

// Only look at bounded, local data files. Never load JS configs or invoke a package manager.
function metadata() {
  const files = new Map()
  let budget = 1024 * 1024
  return (cwd,name) => {
    if (!cwd || /^[\\/]{2}/.test(cwd)) return ''
    const target = path.join(cwd,name)
    if (files.has(target)) return files.get(target)
    if (files.size >= 16) return ''
    files.set(target,'')
    let value = ''
    try {
      for (let p = path.dirname(target); p !== path.dirname(p); p = path.dirname(p))
        if (fs.lstatSync(p).isSymbolicLink()) return ''
      const stat = fs.lstatSync(target)
      if (!stat.isFile() || stat.size > Math.min(budget,512 * 1024)) return ''
      budget -= stat.size
      value = fs.readFileSync(target, 'utf8').replace(/^\uFEFF/, '')
      if (name === 'package.json') value = JSON.parse(value)?.scripts
    } catch { value = '' }
    files.set(target,value)
    return value
  }
}

const hints = {
  cargo: 'Check one crate with cargo check -p <crate> -j 1.',
  native: 'Inspect the build log or plan a single target with -j1.',
  cmake: 'Inspect CMakeCache.txt or plan --target <target> --parallel 1.',
  gradle: 'Check one module or test with --no-parallel --max-workers=1.',
  maven: 'Select one module with -pl <module> and one thread with -T 1.',
  dotnet: 'Use dotnet test --no-build --filter <case> -m:1 on existing outputs.',
  pytest: 'Run one pytest file without xdist workers (use -n 0 with xdist).',
  test: 'Select one test file and use one worker, for example playwright test <file> --workers=1.',
  web: 'Lint the changed files or run a focused unit test. Leave production bundling pending.',
  docker: 'Inspect the Dockerfile or validate Compose with docker compose config --quiet.',
  media: 'Inspect metadata with ffprobe or review render settings without encoding or rendering.'
}

// Three or more workers, unbounded parallelism, and auto sizing are pressure signals.
// Numeric values of one or two alone cannot make an expensive release or render cheap.
function jobs(value) {
  if (value == null) return undefined
  if (/^(auto|logical|all|max|[0-9.]+[%c]|\$.*)$/i.test(value) || value === '') return true
  return Number(value) === 0 || Number(value) > 2
}
const flag = (s, names) => s.match(new RegExp('(?:^|\\s)(?:' + names + ')(?:[=: ]?([0-9.]+[%c]?|auto|logical|all|max|\\$\\S+))?(?=\\s|$)', 'i'))?.[1]
const parallel = (s, names) => jobs(flag(s, names)) ?? (new RegExp('(?:^|\\s)(?:' + names + ')(?=\\s|$)','i').test(s) || undefined)

function workload(tool, args, read, env) {
  const s = args.join(' ').toLowerCase()
  const has = re => re.test(s)
  if (has(/(?:^| )--help(?: |$)/) || /^(-h|--version|-version|help|version)( |$)/.test(s)) return
  const build = /(?:^| )(build|test|bench|install|rustc)(?: |$)/
  if (tool === 'cargo') {
    if (has(/(?:^| )tauri build\b/)) return hints.cargo
    if (!has(build)) return
    const settings = () => (read('.cargo/config.toml') || read('.cargo/config')).match(/^\s*\[build\]\s*([^[]*)/m)?.[1].match(/^\s*jobs\s*=\s*(\d+)/m)?.[1]
    const wide = parallel(s,'-j|--jobs') ?? jobs(env.CARGO_BUILD_JOBS ?? settings())
    if (wide || has(/--release\b|--profile[ =](release|bench)|\bbench\b/) ||
      (wide !== false && (has(/--workspace\b|--all\b|--all-targets\b/) ||
        (has(/^build\b/) && !has(/(?:^| )(-p|--package)\b/)) ||
        (has(/^test\b/) && /^\s*\[workspace\]/m.test(read('Cargo.toml')) && !has(/(?:^| )(-p|--package|--test|--lib)\b/))))) return hints.cargo
  }
  if (tool === 'tauri' && has(/^build\b/)) return hints.cargo
  if ((['next','vite','nuxt','astro','ng','turbo','nx'].includes(tool) && has(/(?:^| )(?:run )?build\b/)) ||
      (tool === 'webpack' && !has(/^(serve|configtest|info)\b/) && !has(/--mode[ =]development/)) ||
      (tool === 'rollup' && has(/(?:^| )(-c|--config)\b/))) return hints.web
  if (/^(gradle|gradlew)$/.test(tool) && has(/(?:^|[ :])(build|assemble\w*|bundle\w*|test\w*|check|compile\w*|bootjar)(?: |$)/)) {
    if (has(/--dry-run\b/)) return
    const properties = read('gradle.properties')
    const wide = parallel(s,'--max-workers') ?? jobs(properties.match(/^\s*org\.gradle\.workers\.max\s*=\s*(\d+)/m)?.[1])
    if (wide || has(/(?:assemble|bundle)\w*release\b/) ||
        (wide !== false && !has(/--no-parallel/) && (has(/--parallel\b|(?:^| )build\b/) ||
          /^\s*org\.gradle\.parallel\s*=\s*true/m.test(properties)))) return hints.gradle
  }
  if (/^(mvn|mvnw)$/.test(tool) && has(/(?:^| )(compile|test|package|install|verify|deploy)(?: |$)/)) {
    const wide = parallel(s,'-t|--threads') ?? parallel(read('.mvn/maven.config'),'-t|--threads')
    if (wide || (wide !== false && has(/\b(package|install|verify|deploy)\b/) &&
        (has(/\bclean\b/) || /<modules>/.test(read('pom.xml'))))) return hints.maven
  }
  if (tool === 'msbuild' || (tool === 'dotnet' && has(/^(build|publish|pack|test|msbuild)\b/))) {
    const wide = parallel(s,'[/-]m|[/-]maxcpucount')
    if (wide || has(/(?:-c |--configuration[ =]|configuration=)release\b|^publish\b|publish(aot|trimmed)=true/) ||
        (wide !== false && !has(/--no-build|--no-dependencies/) &&
          (has(/\.slnx?\b|[/-]t:rebuild/) || (tool === 'msbuild' && !has(/[/-]t:/)) ||
           (tool === 'dotnet' && has(/^build\b/) && (!has(/\.\w+proj\b/) || /<BuildInParallel>\s*true/i.test(read('Directory.Build.props'))))))) return hints.dotnet
  }
  if (['make','mingw32-make','ninja','cmake'].includes(tool)) {
    if (has(/(?:^| )(-n|--dry-run|--just-print)(?: |$)|(?:^| )clean$/)) return
    if (tool === 'cmake' && !has(/--build\b/)) return
    if (tool === 'ninja' && has(/(?:^| )-t\b/)) return
    const wide = parallel(s,'-j|--jobs|--parallel') ?? (tool === 'cmake' ? jobs(env.CMAKE_BUILD_PARALLEL_LEVEL) :
      tool === 'ninja' ? true : parallel(env.MAKEFLAGS || '', '-j|--jobs'))
    if (wide || has(/--config[ =]release\b/) || (wide !== false && tool === 'cmake' &&
        /CMAKE_GENERATOR:INTERNAL=(Ninja|Visual Studio)/.test(read('CMakeCache.txt')))) return tool === 'cmake' ? hints.cmake : hints.native
  }
  if (tool === 'docker' || tool === 'docker-compose') {
    if (!has(/^(logs|ps|inspect|run|exec|pull|push|images|history|tag|compose logs)\b/) &&
        has(/(?:^| )(?:buildx |image )?build(?: |$)|(?:^| )--build\b|(?:^| )buildx bake\b/)) return hints.docker
  }
  if (tool === 'pytest' || tool === 'py.test') {
    if (has(/--collect-only\b|--co\b/)) return
    const opts = () => env.PYTEST_ADDOPTS ?? (read('pytest.ini') || read('pyproject.toml')).match(/^\s*addopts\s*=\s*(.*)/m)?.[1].replace(/["',\[\]]/g,' ')
    const count = flag(s,'-n|--numprocesses') ?? flag(opts() || '', '-n|--numprocesses')
    if ((count !== '0' && jobs(count)) || has(/--benchmark-only\b/)) return hints.pytest
  }
  if (['jest','vitest','playwright','cypress','node'].includes(tool) && !has(/--runinband\b/) &&
      (parallel(s,'--workers|--maxworkers|--test-concurrency') || has(/--coverage\b|--parallel\b/))) return hints.test
  if (/^(python[\d.]*|py)$/.test(tool) && has(/(?:^| )(-m (build|torch\.distributed\.run)|setup\.py (build|bdist_wheel)|(?:\S+\/)?train\.py (?:.* )?--epochs)\b/)) return hints.native
  if (tool === 'ffmpeg' && has(/(?:^| )-i \S+ .+/) && !has(/(?:^| )-(?:c|codec)(?::v)? copy\b|-(?:frames:v|vframes) 1\b/) &&
      !has(/(?:^| )-threads[ =][12]\b/)) return hints.media
  if (tool === 'blender' && has(/(?:^| )(-a|-f|-p|--python|--python-expr|--render-anim|--render-frame)(?: |$)/)) return hints.media
  if (['stress-ng','torchrun'].includes(tool) || (tool === 'bazel' && has(/^build\b/))) return hints.native
}

// Split only at unquoted shell boundaries. Preserve argument case for script names.
function* commands(text) {
  let word = '', quote = '', words = []
  for (let i=0; i<=text.length; i++) {
    const c = text[i] ?? '\n'
    if (quote && i < text.length) {
      if (c === quote) quote = ''
      else if (c === '\\' && text[i+1] === quote && quote === '"') word += text[++i]
      else word += c
    } else if (c === '"' || c === "'") quote = c
    else if (/\s|[;&|()]/.test(c)) {
      if (word) words.push(word)
      word = ''
      if (/[\r\n;&|()]/.test(c) && words.length) { yield words; words = [] }
    } else word += c
  }
}

export function inspectShell(text, cwd, desktop) {
  const rank = ['safe','headless','heavy','gui','browser','notification','capture','focus','input']
  let kind = 'safe', alternative
  const mark = (value, hint) => {
    if (rank.indexOf(value) > rank.indexOf(kind)) { kind = value; alternative = hint }
  }
  const lookup = metadata()
  let remaining = 128, bytes = 512 * 1024
  function visit(source, dir, depth, inherited, tail = []) {
    if (remaining <= 0 || depth > 8 || (depth && (bytes -= source.length) < 0)) return
    const env = {...inherited}
    for (const words of commands(source)) {
      if (--remaining < 0) return
      const line = (tail.length ? words.concat(tail) : words).join(' ')
      if (!/^(?:git|rg|grep|cat|Get-Content|Select-String|tail|head)\s/i.test(line) || /[$\x60]/.test(line))
        mark(desktop(line))
      let i = 0
      if (/^(env|cross-env|set|export)$/i.test(words[i])) i++
      while (/^(?:\$env:)?\w+=/i.test(words[i])) {
        const [key,...value] = words[i++].split('=')
        env[key.replace(/^\$env:/i,'').toUpperCase()] = value.join('=')
      }
      if (!words[i]) continue
      const base = v => path.win32.basename(v).toLowerCase().replace(/\.(exe|cmd|bat|ps1|sh)$/,'')
      let tool = base(words[i++])
      let args = words.slice(i).concat(tail)
      if (['cd','set-location','pushd'].includes(tool) && args.length) {
        dir = path.resolve(dir, args.at(-1))
        continue
      }
      if (['cmd','powershell','pwsh','sh','bash','zsh'].includes(tool)) {
        const option = args.findIndex(x => /^(\/c|-c|-lc|-command)$/i.test(x))
        if (option >= 0) visit(args.slice(option+1).join(' '),dir,depth+1,env)
        continue
      }
      if (tool === 'notnow' && args[0] === 'manage' && args[1]) { tool = base(args[1]); args = args.slice(2) }
      if (tool === 'node' && /(?:^|[\\/])notnow\.js$/i.test(args[0]) && args[1] === 'manage' && args[2]) {
        tool = base(args[2]); args = args.slice(3)
      }
      if (tool === 'npx' || tool === 'bunx' || tool === 'corepack') {
        const at = args.findIndex(x => !x.startsWith('-'))
        if (at < 0) continue
        tool = base(args[at]).split('@')[0]
        args = args.slice(at+1)
      }
      if (/^(python[\d.]*|py)$/.test(tool) && args.includes('-m') && ['pytest','py.test'].includes(args[args.indexOf('-m')+1])) {
        args = args.slice(args.indexOf('-m')+2)
        tool = 'pytest'
      }
      let root = dir
      if (/^(npm|yarn|pnpm|bun)$/.test(tool)) {
        const inline = args.findIndex(x => /^(--prefix|--cwd|--dir)=/.test(x))
        if (inline >= 0) root = path.resolve(dir,args.splice(inline,1)[0].split('=').slice(1).join('='))
        const at = args.findIndex(x => /^(--prefix|--cwd|--dir|-C)$/.test(x))
        if (at >= 0 && args[at+1]) root = path.resolve(dir,args.splice(at,2)[1])
      }
      const read = name => lookup(root,name)
      if (/^(npm|yarn|pnpm|bun)$/.test(tool)) {
        const multi = args.some(x => /^(--workspaces|-r|--recursive|--parallel)$/.test(x))
        while (args.length && /^(--silent|-s|--if-present|--workspaces|-r|--recursive|--parallel|--yes|-y|--)$/.test(args[0])) args.shift()
        if (args[0] === 'run' && args[1] === '--silent') args.splice(1,1)
        if (args.includes('--')) args.splice(args.indexOf('--'),1)
        const [action, ...rest] = args
        const run = /^(run|run-script)$/.test(action)
        const name = run ? rest[0] : action
        if (!name) continue
        if (multi && /^(build|test|compile|bundle)/.test(name)) mark('heavy',hints.web)
        if ((tool === 'bun' && name === 'build' && !run && rest.length) ||
            (action === 'workspaces' && rest.includes('foreach') && rest.includes('build'))) mark('heavy',hints.web)
        if (['exec','dlx','x'].includes(action)) {
          if (rest.length) visit(rest.join(' '),root,depth+1,env)
          continue
        }
        if (!run && tool === 'npm' && ['ci','install','i'].includes(name)) {
          const scripts = read('package.json')
          if (!rest.includes('--ignore-scripts')) {
            for (const key of ['preinstall','install','postinstall','prepare'])
              if (typeof scripts?.[key] === 'string') visit(scripts[key],root,depth+1,env)
          }
          continue
        }
        if (!run && tool === 'npm' && !['test','start','restart','t'].includes(name)) continue
        const scripts = read('package.json')
        const script = name === 't' && tool === 'npm' ? 'test' : name
        if (typeof scripts?.[script] === 'string') {
          const lifecycle = tool === 'npm' || tool === 'bun'
          for (const key of lifecycle ? ['pre'+script,script,'post'+script] : [script]) {
            if (typeof scripts[key] === 'string') visit(scripts[key],root,depth+1,env,key === script ? (run ? rest.slice(1) : rest) : [])
          }
        } else if (/^(build:heavy|build:prod|build:release|test:e2e:parallel)$/.test(name)) mark('heavy',hints.web)
        else if (!run && tool !== 'npm') visit(args.join(' '),root,depth+1,env)
        continue
      }
      if (tool === 'cmake' && args.includes('--build')) {
        const dirName = args[args.indexOf('--build')+1]
        if (dirName && !dirName.startsWith('-')) root = path.resolve(dir,dirName)
      }
      const hint = workload(tool,args,read,env)
      if (hint) mark('heavy',hint)
    }
  }
  visit(text,cwd,0,{})
  return {kind, alternative}
}
